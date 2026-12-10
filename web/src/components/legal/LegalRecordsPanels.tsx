import { useState } from "react";
import { Link } from "react-router";
import { toast } from "sonner";
import {
  getConsents,
  getMyLegal,
  LEGAL_KIND_PATHS,
  LEGAL_SOURCE_LABELS,
  setConsent,
} from "@/api/legal";
import { useAsync } from "@/hooks/useAsync";
import { Panel } from "@/components/ui/Panel";
import { formatDate, formatDateTime } from "@/lib/utils";
import { errorMessage } from "@/lib/serverErrors";

/**
 * Under Your data (GDPR_PLAN.md Phase 2): the optional uses of your data you
 * can switch on or off, and which versions of the terms and the privacy
 * notice you accepted or were shown, and when.
 *
 * A purpose Leash does not offer cannot be switched on, but one that is on
 * can always be switched off: withdrawing is as easy as giving (Art. 7(3)).
 */
export function LegalRecordsPanels({ userId }: { userId: string }) {
  const consents = useAsync(() => getConsents(), [userId]);
  const legal = useAsync(() => getMyLegal(), [userId]);
  const [busy, setBusy] = useState<string | null>(null);

  async function toggle(purpose: string, granted: boolean) {
    setBusy(purpose);
    try {
      await setConsent(purpose, granted);
      toast.success(granted ? "Turned on. You can turn it off at any time." : "Turned off.");
      consents.reload();
    } catch (e) {
      toast.error(errorMessage(e, "Couldn't change that. Try again."));
    } finally {
      setBusy(null);
    }
  }

  const history = consents.data?.history ?? [];

  return (
    <>
      <Panel title="Optional uses of your data">
        {consents.data && (
          <ul className="divide-y divide-mist">
            {consents.data.purposes.map((p) => (
              <li key={p.key} className="flex items-start justify-between gap-4 py-3 first:pt-0 last:pb-0">
                <div className="min-w-0 text-sm">
                  <p className="font-medium text-ink">{p.name}</p>
                  <p className="text-charcoal/70">{p.description}</p>
                  {p.granted && p.grantedAt && (
                    <p className="mt-0.5 text-xs text-charcoal/50">On since {formatDate(p.grantedAt)}</p>
                  )}
                  {!p.offered && !p.granted && (
                    <p className="mt-0.5 text-xs text-charcoal/50">Leash does not ask for this at the moment.</p>
                  )}
                </div>
                <label className="flex shrink-0 items-center gap-2 text-sm text-charcoal/80">
                  <input
                    type="checkbox"
                    role="switch"
                    className="h-4 w-4 accent-leash"
                    checked={p.granted}
                    disabled={busy === p.key || (!p.offered && !p.granted)}
                    onChange={(e) => toggle(p.key, e.target.checked)}
                  />
                  {p.granted ? "On" : "Off"}
                </label>
              </li>
            ))}
          </ul>
        )}
        {history.length > 0 && (
          <details className="mt-3 text-xs text-charcoal/60">
            <summary className="cursor-pointer">History</summary>
            <ul className="mt-2 space-y-1">
              {history.map((h) => (
                <li key={h.id}>
                  {consents.data?.purposes.find((p) => p.key === h.purpose)?.name ?? h.purpose}: on{" "}
                  {formatDateTime(h.grantedAt)}
                  {h.withdrawnAt && `, off ${formatDateTime(h.withdrawnAt)}`}
                </li>
              ))}
            </ul>
          </details>
        )}
      </Panel>

      <Panel title="Terms and privacy notice">
        {legal.data && (
          <div className="space-y-3 text-sm">
            {legal.data.acceptances.length === 0 && legal.data.acknowledgements.length === 0 ? (
              <p className="text-charcoal/70">No records yet.</p>
            ) : (
              <ul className="space-y-1.5">
                {legal.data.acceptances.map((a) => (
                  <li key={a.documentId} className="text-charcoal/80">
                    You accepted the{" "}
                    <Link to={`${LEGAL_KIND_PATHS.terms}?version=${a.version}`} className="text-leash hover:underline">
                      terms of service, version {a.version}
                    </Link>{" "}
                    on {formatDateTime(a.acceptedAt)}
                    <span className="text-charcoal/50"> · {LEGAL_SOURCE_LABELS[a.source] ?? a.source}</span>
                  </li>
                ))}
                {legal.data.acknowledgements.map((a) => (
                  <li key={a.documentId} className="text-charcoal/80">
                    You were shown the{" "}
                    <Link to={`${LEGAL_KIND_PATHS.privacy_notice}?version=${a.version}`} className="text-leash hover:underline">
                      privacy notice, version {a.version}
                    </Link>{" "}
                    on {formatDateTime(a.acknowledgedAt)}
                    <span className="text-charcoal/50"> · {LEGAL_SOURCE_LABELS[a.source] ?? a.source}</span>
                  </li>
                ))}
              </ul>
            )}
            {legal.data.pending.length > 0 && (
              <p className="rounded-xl bg-fog px-3 py-2 text-charcoal/80">
                There is a new version for you to read. Reload the page to see it.
              </p>
            )}
          </div>
        )}
      </Panel>
    </>
  );
}
