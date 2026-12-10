import { Link, useParams } from "react-router";
import { Fragment, useState } from "react";
import { toast } from "sonner";
import {
  getErrorGroup,
  setErrorStatus,
  type ErrorEvent,
  type ErrorGroup,
  type ErrorStatus,
} from "@/api/monitoring";
import { ApiError } from "@/api/_client";
import { useAsync } from "@/hooks/useAsync";
import { useCursorPager } from "@/hooks/useCursorPager";
import { useSession } from "@/store/session";
import { AdminShell } from "@/components/admin/AdminShell";
import { ORIGIN_LABEL, errorStatusTone, formatCount, timeAgo } from "@/components/admin/monitoring/format";
import { EmptyState } from "@/components/EmptyState";
import { Button } from "@/components/ui/Button";
import { Panel, Stat } from "@/components/ui/Panel";
import { Skeleton } from "@/components/ui/Skeleton";
import { StatusBadge } from "@/components/ui/StatusBadge";
import { cn } from "@/lib/utils";
import { errorMessage } from "@/lib/serverErrors";

/**
 * One problem (STATUS §3-MON, Phase 2): what it is, how often and to whom
 * it happened, the latest stack, and every occurrence. Resolve it when the
 * fix ships — it reopens on its own if it happens again afterwards — or
 * ignore it to stop it showing as open. Both are audited.
 */

const PAGE_SIZE = 20;

const WHEN = new Intl.DateTimeFormat(undefined, {
  month: "short",
  day: "numeric",
  hour: "numeric",
  minute: "2-digit",
  second: "2-digit",
});

function Trace({ text }: { text: string }) {
  if (!text) return <p className="text-sm text-charcoal/55">No stack trace was recorded.</p>;
  return (
    <pre className="max-h-96 overflow-auto rounded-xl bg-ink/[0.04] p-3 font-mono text-[12px] leading-relaxed whitespace-pre text-ink">
      {text}
    </pre>
  );
}

function OccurrenceDetail({ e }: { e: ErrorEvent }) {
  const fields: [string, string][] = [
    ["Message", e.message || "—"],
    ["Path", e.path || "—"],
    ["User", e.user ? `${e.user.name || "(no name)"} · ${e.user.email || e.user.id}` : "Signed out"],
    ["IP address", e.ip ?? "—"],
    ["Source", e.source + (e.appVersion ? ` · app ${e.appVersion}` : "")],
    ["User agent", e.userAgent || "—"],
    ["Request id", e.requestId || "—"],
  ];
  return (
    <div className="space-y-3 px-3 py-3">
      <dl className="grid gap-x-6 gap-y-2 text-xs sm:grid-cols-2">
        {fields.map(([label, value]) => (
          <div key={label} className="min-w-0">
            <dt className="text-charcoal/55">{label}</dt>
            <dd className="break-all font-mono text-ink">{value}</dd>
          </div>
        ))}
      </dl>
      <Trace text={e.stackTrace} />
      {e.metadata?.componentStack && (
        <div>
          <p className="mb-1 text-xs text-charcoal/55">Component stack</p>
          <Trace text={e.metadata.componentStack} />
        </div>
      )}
    </div>
  );
}

function Actions({ group, onChange }: { group: ErrorGroup; onChange: (g: ErrorGroup) => void }) {
  const [busy, setBusy] = useState(false);

  const move = async (status: ErrorStatus, done: string) => {
    setBusy(true);
    try {
      onChange(await setErrorStatus(group.fingerprint, status));
      toast.success(done);
    } catch (e) {
      toast.error(errorMessage(e, "Could not change it"));
    } finally {
      setBusy(false);
    }
  };

  if (group.status === "open") {
    return (
      <div className="flex gap-2">
        <Button size="sm" disabled={busy} onClick={() => move("resolved", "Marked resolved. It reopens if it happens again.")}>
          Resolve
        </Button>
        <Button size="sm" variant="outline" disabled={busy} onClick={() => move("ignored", "Ignored. It keeps counting, quietly.")}>
          Ignore
        </Button>
      </div>
    );
  }
  return (
    <Button size="sm" variant="outline" disabled={busy} onClick={() => move("open", "Reopened.")}>
      Reopen
    </Button>
  );
}

export default function AdminErrorDetailPage() {
  const { fingerprint = "" } = useParams();
  const { currentUser } = useSession();
  const [denied, setDenied] = useState(false);
  const [missing, setMissing] = useState(false);
  const [changed, setChanged] = useState<ErrorGroup | null>(null);
  const [open, setOpen] = useState<number | null>(null);
  const pager = useCursorPager();

  const { data, loading } = useAsync(async () => {
    if (!currentUser) return null;
    try {
      return await getErrorGroup(fingerprint, { cursor: pager.cursor, limit: PAGE_SIZE });
    } catch (e) {
      if (e instanceof ApiError && e.status === 403) setDenied(true);
      else if (e instanceof ApiError && e.status === 404) setMissing(true);
      else throw e;
      return null;
    }
  }, [currentUser?.id, fingerprint, pager.cursor]);

  const group = changed ?? data?.group ?? null;
  const latest = data?.events[0];

  return (
    <AdminShell title="Error" denied={denied}>
      <Link to="/dashboard/admin/monitoring/errors" className="text-sm text-charcoal/60 hover:text-ink hover:underline">
        ← All errors
      </Link>

      {missing ? (
        <div className="mt-6">
          <EmptyState
            title="No such error"
            description="It may have aged out — errors are kept for 90 days."
            actionLabel="All errors"
            actionHref="/dashboard/admin/monitoring/errors"
          />
        </div>
      ) : !data || !group ? (
        <div className="mt-4 space-y-3">
          <Skeleton className="h-20 w-full rounded-2xl" />
          <Skeleton className="h-64 w-full rounded-2xl" />
        </div>
      ) : (
        <div className={cn("mt-4 space-y-4 transition-opacity", loading && "opacity-60")}>
          <div className="flex flex-wrap items-start justify-between gap-4 rounded-2xl border border-mist bg-white p-5">
            <div className="min-w-0 flex-1">
              <div className="flex flex-wrap items-center gap-2">
                <StatusBadge tone={errorStatusTone(group.status)} label={group.status} />
                <span className="rounded-full bg-fog px-2 py-0.5 text-xs text-charcoal/75">
                  {ORIGIN_LABEL[group.origin] ?? group.origin}
                </span>
                {group.route && <span className="break-all font-mono text-xs text-charcoal/60">{group.route}</span>}
              </div>
              <h2 className="mt-2 break-words text-lg font-semibold text-ink">{group.title}</h2>
              {group.exceptionType && <p className="mt-0.5 font-mono text-xs text-charcoal/55">{group.exceptionType}</p>}
              {group.status === "resolved" && group.resolvedAt && (
                <p className="mt-2 text-xs text-charcoal/60">
                  Resolved {timeAgo(group.resolvedAt)}
                  {group.resolvedBy ? ` by ${group.resolvedBy.name || group.resolvedBy.email}` : ""}. It reopens if it
                  happens again.
                </p>
              )}
            </div>
            <Actions group={group} onChange={setChanged} />
          </div>

          <div className="grid grid-cols-2 gap-3 sm:grid-cols-4">
            <Stat label="Occurrences" value={formatCount(group.eventCount)} />
            <Stat label="Signed-in users hit" value={formatCount(data.usersAffected)} />
            <Stat label="First seen" value={timeAgo(group.firstSeenAt)} />
            <Stat label="Last seen" value={timeAgo(group.lastSeenAt)} />
          </div>

          {latest && pager.page === 0 && (
            <Panel title="Latest occurrence" action={<span className="text-xs text-charcoal/55">{WHEN.format(new Date(latest.occurredAt))}</span>}>
              {latest.message && <p className="mb-3 whitespace-pre-wrap break-words text-sm text-ink">{latest.message}</p>}
              <Trace text={latest.stackTrace} />
            </Panel>
          )}

          <Panel title="Occurrences">
            {data.events.length === 0 ? (
              <p className="text-sm text-charcoal/55">None kept — occurrences are kept for 90 days.</p>
            ) : (
              <div className="-mx-5 overflow-x-auto px-5">
                <table className="w-full min-w-[640px] text-left text-sm">
                  <thead className="text-xs text-charcoal/55">
                    <tr>
                      <th className="pb-2 font-medium">When</th>
                      <th className="pb-2 font-medium">Where</th>
                      <th className="pb-2 font-medium">Who</th>
                      <th className="pb-2 font-medium">Source</th>
                    </tr>
                  </thead>
                  <tbody>
                    {data.events.map((e) => {
                      const expanded = open === e.id;
                      return (
                        <Fragment key={e.id}>
                          <tr
                            className={cn("cursor-pointer border-t border-mist/70 align-top hover:bg-fog/60", expanded && "bg-fog/60")}
                            onClick={() => setOpen(expanded ? null : e.id)}
                          >
                            <td className="whitespace-nowrap py-2 pr-3 font-mono text-xs text-charcoal/70">
                              <button
                                type="button"
                                aria-expanded={expanded}
                                className="hover:underline"
                                onClick={(ev) => {
                                  ev.stopPropagation();
                                  setOpen(expanded ? null : e.id);
                                }}
                              >
                                {WHEN.format(new Date(e.occurredAt))}
                              </button>
                            </td>
                            <td className="py-2 pr-3">
                              {e.method && <span className="mr-2 font-mono text-[11px] font-semibold text-charcoal/60">{e.method}</span>}
                              <span className="break-all font-mono text-[13px] text-ink">{e.path || e.route || "—"}</span>
                            </td>
                            <td className="max-w-[220px] truncate py-2 pr-3 text-xs text-charcoal/80">
                              {e.user ? e.user.email || e.user.id : <span className="text-charcoal/45">signed out</span>}
                            </td>
                            <td className="py-2 text-xs text-charcoal/70">
                              {e.source}
                              {e.appVersion && <span className="block font-mono text-[11px] text-charcoal/50">{e.appVersion}</span>}
                            </td>
                          </tr>
                          {expanded && (
                            <tr className="bg-fog/40">
                              <td colSpan={4}>
                                <OccurrenceDetail e={e} />
                              </td>
                            </tr>
                          )}
                        </Fragment>
                      );
                    })}
                  </tbody>
                </table>
              </div>
            )}

            {(pager.page > 0 || data.nextCursor) && (
              <div className="mt-4 flex items-center justify-center gap-3">
                <Button variant="outline" size="sm" disabled={pager.page === 0} onClick={pager.prev}>
                  Newer
                </Button>
                <span className="font-mono text-xs text-charcoal/55">page {pager.page + 1}</span>
                <Button variant="outline" size="sm" disabled={!data.nextCursor} onClick={() => pager.next(data.nextCursor)}>
                  Older
                </Button>
              </div>
            )}
          </Panel>
        </div>
      )}
    </AdminShell>
  );
}
