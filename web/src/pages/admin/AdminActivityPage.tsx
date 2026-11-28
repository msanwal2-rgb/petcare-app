import { useSearchParams } from "react-router";
import { useEffect, useMemo, useState, type FormEvent } from "react";
import {
  ACTIVITY_SOURCES,
  getActivity,
  getActivityCatalogue,
  type ActivityFilters,
} from "@/api/monitoring";
import { searchAdminUsers } from "@/api/admin";
import { ApiError } from "@/api/_client";
import { useAsync } from "@/hooks/useAsync";
import { useCursorPager } from "@/hooks/useCursorPager";
import { useSession } from "@/store/session";
import { AdminShell } from "@/components/admin/AdminShell";
import { ActivityTimeline } from "@/components/admin/monitoring/ActivityTimeline";
import {
  CATEGORY_LABEL,
  ROLE_LABEL,
  sourceLabel,
  type ActivityFilterChange,
} from "@/components/admin/monitoring/activity";
import { formatCount } from "@/components/admin/monitoring/format";
import { EmptyState } from "@/components/EmptyState";
import { Button } from "@/components/ui/Button";
import { Field, Input, Select } from "@/components/ui/Field";
import { SegmentedControl, type Segment } from "@/components/ui/SegmentedControl";
import { Skeleton } from "@/components/ui/Skeleton";
import { cn } from "@/lib/utils";

/**
 * The activity log (STATUS §3-MON, Phase 3). Admin only.
 *
 * Every business action — a booking requested, a vet declining, days
 * published, a refund — recorded in the action's own transaction. Filters in
 * one row, the window first; every filter in the URL, so a view is a link.
 * The user filter matches what someone did <i>and</i> what was done to them,
 * and takes an id or an email (looked up through the users search).
 */

const PAGE_SIZE = 50;

type ActivityRange = "24h" | "7d" | "30d" | "90d" | "1y";

const RANGES: readonly Segment<ActivityRange>[] = [
  { value: "24h", label: "24 hours" },
  { value: "7d", label: "7 days" },
  { value: "30d", label: "30 days" },
  { value: "90d", label: "90 days" },
  { value: "1y", label: "1 year" },
];

const RANGE_DAYS: Record<ActivityRange, number> = { "24h": 1, "7d": 7, "30d": 30, "90d": 90, "1y": 365 };

function isRange(value: string | null): value is ActivityRange {
  return RANGES.some((r) => r.value === value);
}

/** The window ending now, rounded to the minute so a re-render does not change the request. */
function windowFor(range: ActivityRange): { from: string; to: string } {
  const to = Math.ceil(Date.now() / 60_000) * 60_000;
  return { from: new Date(to - RANGE_DAYS[range] * 86_400_000).toISOString(), to: new Date(to).toISOString() };
}

export default function AdminActivityPage() {
  const { currentUser } = useSession();
  const [params, setParams] = useSearchParams();
  const [denied, setDenied] = useState(false);
  const pager = useCursorPager();

  const rangeParam = params.get("range");
  const range: ActivityRange = isRange(rangeParam) ? rangeParam : "7d";
  const category = params.get("category") ?? "";
  const action = params.get("action") ?? "";
  const role = params.get("role") ?? "";
  const source = params.get("source") ?? "";
  const userId = params.get("userId") ?? "";
  const targetType = params.get("targetType") ?? "";
  const targetId = params.get("targetId") ?? "";

  const [who, setWho] = useState(userId);
  const [lookup, setLookup] = useState<{ error?: string; choices?: { id: string; name: string; email: string }[] }>({});
  // eslint-disable-next-line react-hooks/exhaustive-deps
  useEffect(() => setWho(userId), [userId]);

  const filterKey = [range, category, action, role, source, userId, targetType, targetId].join("|");
  const [refreshed, setRefreshed] = useState(0);
  // eslint-disable-next-line react-hooks/exhaustive-deps
  const span = useMemo(() => windowFor(range), [filterKey, refreshed]);

  const update = (changes: Record<string, string>) => {
    const next = new URLSearchParams(params);
    for (const [key, value] of Object.entries(changes)) {
      if (value) next.set(key, value);
      else next.delete(key);
    }
    pager.reset();
    setParams(next, { replace: true });
  };

  const { data: catalogue } = useAsync(async () => {
    if (!currentUser) return null;
    try {
      return await getActivityCatalogue();
    } catch (e) {
      if (e instanceof ApiError && e.status === 403) {
        setDenied(true);
        return null;
      }
      throw e;
    }
  }, [currentUser?.id]);

  const { data, loading, error } = useAsync(async () => {
    if (!currentUser) return null;
    const filters: ActivityFilters = {
      ...span,
      category: category || undefined,
      action: action || undefined,
      role: role || undefined,
      source: source || undefined,
      userId: userId || undefined,
      targetType: targetType || undefined,
      targetId: targetId || undefined,
      cursor: pager.cursor,
      limit: PAGE_SIZE,
    };
    try {
      return await getActivity(filters);
    } catch (e) {
      if (e instanceof ApiError && e.status === 403) {
        setDenied(true);
        return null;
      }
      throw e;
    }
  }, [currentUser?.id, span, pager.cursor]);

  const actions = (catalogue?.actions ?? []).filter((a) => !category || a.category === category);

  /** An id is used as typed; an email (or a name) is looked up, and one match is taken. */
  const applyWho = async (e: FormEvent) => {
    e.preventDefault();
    const typed = who.trim();
    setLookup({});
    if (!typed || !/[@\s]/.test(typed)) {
      update({ userId: typed });
      return;
    }
    try {
      const page = await searchAdminUsers({ q: typed, limit: 5 });
      const exact = page.items.find((u) => u.email.toLowerCase() === typed.toLowerCase());
      if (exact || page.items.length === 1) {
        const pick = exact ?? page.items[0];
        setWho(pick.id);
        update({ userId: pick.id });
      } else if (page.items.length === 0) {
        setLookup({ error: "No account matches that" });
      } else {
        setLookup({ choices: page.items.map((u) => ({ id: u.id, name: u.name, email: u.email })) });
      }
    } catch {
      setLookup({ error: "Couldn't look that up. Try the user id." });
    }
  };

  const onFilter = (change: ActivityFilterChange) => {
    if (change.userId) setWho(change.userId);
    update(change as Record<string, string>);
  };

  const badFilter = error instanceof ApiError && error.status === 400 ? error : null;
  const named = data?.items.flatMap((i) => [i.actor, i.subject]).find((p) => p?.id === userId);

  return (
    <AdminShell
      title="Activity"
      lede="Every business action — who did what, to whom, and from where. Recorded with the action itself, so nothing is missing."
      denied={denied}
    >
      <div className="space-y-3">
        <div className="flex flex-wrap items-center gap-3">
          <SegmentedControl label="Time range" segments={RANGES} value={range} onChange={(v) => update({ range: v })} />
          <div className="w-40">
            <Select aria-label="Category" value={category} onChange={(e) => update({ category: e.target.value, action: "" })}>
              <option value="">Every kind</option>
              {(catalogue?.categories ?? []).map((c) => (
                <option key={c} value={c}>
                  {CATEGORY_LABEL[c] ?? c}
                </option>
              ))}
            </Select>
          </div>
          <div className="w-56">
            <Select aria-label="Action" value={action} onChange={(e) => update({ action: e.target.value })}>
              <option value="">Every action</option>
              {actions.map((a) => (
                <option key={a.name} value={a.name}>
                  {a.label}
                </option>
              ))}
            </Select>
          </div>
          <div className="w-36">
            <Select aria-label="Acting as" value={role} onChange={(e) => update({ role: e.target.value })}>
              <option value="">Anyone</option>
              {(catalogue?.roles ?? []).map((r) => (
                <option key={r} value={r}>
                  {ROLE_LABEL[r] ?? r}
                </option>
              ))}
            </Select>
          </div>
          <div className="w-36">
            <Select aria-label="Source" value={source} onChange={(e) => update({ source: e.target.value })}>
              <option value="">Every source</option>
              {ACTIVITY_SOURCES.map((s) => (
                <option key={s} value={s}>
                  {sourceLabel(s)}
                </option>
              ))}
            </Select>
          </div>
        </div>

        <form onSubmit={applyWho} className="grid gap-3 sm:grid-cols-[minmax(0,22rem)_auto] sm:items-end">
          <Field
            label="User — as actor or subject"
            htmlFor="act-user"
            error={lookup.error ?? badFilter?.issues?.find((i) => i.path === "userId")?.message}
          >
            <Input id="act-user" value={who} onChange={(e) => setWho(e.target.value)} placeholder="u1 or maya.chen@example.com" />
          </Field>
          <div className="flex gap-2">
            <Button type="submit" size="sm">
              Apply
            </Button>
            {(userId || who) && (
              <Button
                type="button"
                variant="outline"
                size="sm"
                onClick={() => {
                  setWho("");
                  setLookup({});
                  update({ userId: "" });
                }}
              >
                Clear
              </Button>
            )}
          </div>
        </form>

        {lookup.choices && (
          <div className="rounded-2xl border border-mist bg-white p-3 text-sm">
            <p className="text-xs text-charcoal/60">Several accounts match. Pick one:</p>
            <ul className="mt-2 flex flex-wrap gap-2">
              {lookup.choices.map((u) => (
                <li key={u.id}>
                  <button
                    type="button"
                    className="rounded-full border border-mist px-3 py-1 text-xs hover:border-ink/30"
                    onClick={() => {
                      setLookup({});
                      setWho(u.id);
                      update({ userId: u.id });
                    }}
                  >
                    {u.name} <span className="font-mono text-charcoal/55">{u.email}</span>
                  </button>
                </li>
              ))}
            </ul>
          </div>
        )}

        {(userId || targetId) && (
          <div className="flex flex-wrap gap-2 text-xs">
            {userId && (
              <span className="inline-flex items-center gap-2 rounded-full bg-fog px-3 py-1">
                By or to <strong className="font-medium text-ink">{named?.name || userId}</strong>
                <button type="button" aria-label="Clear the user filter" className="text-charcoal/55 hover:text-ink" onClick={() => update({ userId: "" })}>
                  ✕
                </button>
              </span>
            )}
            {targetId && (
              <span className="inline-flex items-center gap-2 rounded-full bg-fog px-3 py-1">
                About {targetType.replace(/_/g, " ")} <span className="font-mono">{targetId}</span>
                <button
                  type="button"
                  aria-label="Clear the target filter"
                  className="text-charcoal/55 hover:text-ink"
                  onClick={() => update({ targetType: "", targetId: "" })}
                >
                  ✕
                </button>
              </span>
            )}
          </div>
        )}
      </div>

      <div className="mt-5">
        {badFilter && (
          <p className="mb-3 text-sm text-leash" role="alert">
            {badFilter.issues?.[0]?.message ?? badFilter.message}
          </p>
        )}

        {!data && loading ? (
          <div className="space-y-2">
            {Array.from({ length: 8 }).map((_, i) => (
              <Skeleton key={i} className="h-14 w-full rounded-xl" />
            ))}
          </div>
        ) : !data || data.items.length === 0 ? (
          <EmptyState title="Nothing happened that matches" description="Try a longer time range, or clear a filter." />
        ) : (
          <div className={cn("transition-opacity", loading && "opacity-60")}>
            <div className="mb-3 flex items-center justify-between gap-3">
              <p className="font-mono text-sm text-charcoal/60">
                {data.totalCapped ? "10,000+" : formatCount(data.total)} action{data.total === 1 ? "" : "s"}
              </p>
              <button
                type="button"
                onClick={() => {
                  pager.reset();
                  setRefreshed((n) => n + 1);
                }}
                className="text-xs text-charcoal/55 hover:text-ink hover:underline"
              >
                Refresh
              </button>
            </div>

            <ActivityTimeline items={data.items} onFilter={onFilter} />

            <div className="mt-4 flex items-center justify-center gap-3">
              <Button variant="outline" size="sm" disabled={pager.page === 0} onClick={pager.prev}>
                Newer
              </Button>
              <span className="font-mono text-xs text-charcoal/55">page {pager.page + 1}</span>
              <Button variant="outline" size="sm" disabled={!data.nextCursor} onClick={() => pager.next(data.nextCursor)}>
                Older
              </Button>
            </div>
          </div>
        )}
      </div>
    </AdminShell>
  );
}
