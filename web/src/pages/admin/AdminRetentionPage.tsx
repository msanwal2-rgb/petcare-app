import { useState } from "react";
import { getRetention, RETENTION_RUN_LABELS, RETENTION_RUN_TONES } from "@/api/retention";
import { useAsync } from "@/hooks/useAsync";
import { useSession } from "@/store/session";
import { ApiError } from "@/api/_client";
import { AdminShell } from "@/components/admin/AdminShell";
import { Panel } from "@/components/ui/Panel";
import { Skeleton } from "@/components/ui/Skeleton";
import { StatusBadge } from "@/components/ui/StatusBadge";
import { formatDateTime } from "@/lib/utils";

/**
 * Retention (GDPR_PLAN.md Phase 5): what the retention job keeps and for how
 * long, what its last runs did, and the deleted-accounts register. Read only;
 * the job runs on the server every 6 hours.
 */
export default function AdminRetentionPage() {
  const { currentUser } = useSession();
  const [denied, setDenied] = useState(false);

  const { data, loading } = useAsync(async () => {
    if (!currentUser) return null;
    try {
      return await getRetention();
    } catch (e) {
      if (e instanceof ApiError && e.status === 403) {
        setDenied(true);
        return null;
      }
      throw e;
    }
  }, [currentUser?.id]);

  const last = data?.runs[0];

  return (
    <AdminShell
      title="Retention"
      lede="Personal data is kept only as long as its rule says. The job runs every 6 hours; each run is listed with what it changed."
      denied={denied}
    >
      {loading || !data ? (
        <Skeleton className="h-64 w-full rounded-2xl" />
      ) : (
        <div className="space-y-5">
          {data.accountsBack > 0 && (
            <p role="alert" className="rounded-xl border border-leash/40 bg-leash/10 px-3 py-2 text-sm text-ink">
              {data.accountsBack} erased account{data.accountsBack === 1 ? " is" : "s are"} back in the database — it looks
              restored from a backup. Run the restore reconcile (deploy/README.md) before anything else.
            </p>
          )}

          <div className="grid gap-5 lg:grid-cols-2">
            <Panel title="Last run">
              {last ? (
                <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1.5 text-sm">
                  <dt className="text-charcoal/60">Started</dt>
                  <dd className="text-ink">{formatDateTime(last.startedAt)}</dd>
                  <dt className="text-charcoal/60">Outcome</dt>
                  <dd>
                    <StatusBadge tone={RETENTION_RUN_TONES[last.status]} label={RETENTION_RUN_LABELS[last.status]} />
                  </dd>
                  {last.error && (
                    <>
                      <dt className="text-charcoal/60">Failed</dt>
                      <dd className="break-words font-mono text-xs text-leash">{last.error}</dd>
                    </>
                  )}
                </dl>
              ) : (
                <p className="text-sm text-charcoal/70">The job has not run yet. It starts a minute after the API.</p>
              )}
            </Panel>

            <Panel title="Deleted-accounts register">
              {data.register.enabled ? (
                <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1.5 text-sm">
                  <dt className="text-charcoal/60">Accounts listed</dt>
                  <dd className="font-mono text-ink">{data.register.entries}</dd>
                  <dt className="text-charcoal/60">Kept for finance records</dt>
                  <dd className="font-mono text-ink">{data.register.financeHolds}</dd>
                  <dt className="text-charcoal/60">Waiting on the payment provider</dt>
                  <dd className="font-mono text-ink">{data.register.providerPending}</dd>
                </dl>
              ) : (
                <p className="text-sm text-leash">
                  Not configured. Without it, restoring a backup could bring erased accounts back.
                </p>
              )}
              <p className="mt-3 text-xs text-charcoal/60">
                Ids only, in a database of its own. The API checks it at every start.
              </p>
            </Panel>
          </div>

          <Panel title="Rules">
            <ul className="divide-y divide-mist">
              {data.rules.map((rule) => (
                <li key={rule.name} className="flex flex-wrap items-baseline gap-x-4 gap-y-1 py-2.5 text-sm">
                  <span className="min-w-0 flex-1 text-ink">{rule.what}</span>
                  <span className="text-charcoal/70">{rule.period}</span>
                  <span className="w-24 text-right font-mono text-xs text-charcoal/60" title="Decision (GDPR_PLAN.md Part B)">
                    {rule.decision}
                    {rule.decisionOpen && " · open"}
                  </span>
                  <span className="w-20 text-right font-mono text-xs text-ink" title="Changed on the last run">
                    {last ? (last.counts[rule.name] ?? 0) : "—"}
                  </span>
                </li>
              ))}
            </ul>
          </Panel>

          {data.runs.length > 1 && (
            <Panel title="Earlier runs">
              <ul className="space-y-1.5 text-sm">
                {data.runs.slice(1).map((run) => (
                  <li key={run.id} className="flex flex-wrap items-center gap-x-4 gap-y-1">
                    <span className="min-w-0 flex-1 text-charcoal/80">{formatDateTime(run.startedAt)}</span>
                    <span className="font-mono text-xs text-charcoal/60">
                      {Object.values(run.counts).reduce((a, b) => a + b, 0)} changed
                    </span>
                    <StatusBadge tone={RETENTION_RUN_TONES[run.status]} label={RETENTION_RUN_LABELS[run.status]} />
                  </li>
                ))}
              </ul>
            </Panel>
          )}
        </div>
      )}
    </AdminShell>
  );
}
