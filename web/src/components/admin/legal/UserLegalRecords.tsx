import { getAdminUserLegal, LEGAL_SOURCE_LABELS } from "@/api/legal";
import { useAsync } from "@/hooks/useAsync";
import { Panel } from "@/components/ui/Panel";
import { formatDateTime } from "@/lib/utils";

/**
 * One person's terms acceptances, notice acknowledgements and consents
 * (GDPR_PLAN.md Phase 2), on the admin user page. Privacy staff only; the
 * API re-checks and answers nothing to anyone else.
 */
export function UserLegalRecords({ userId }: { userId: string }) {
  const { data } = useAsync(() => getAdminUserLegal(userId).catch(() => null), [userId]);
  if (!data) return null;

  const empty = data.acceptances.length + data.acknowledgements.length + data.consents.length === 0;

  return (
    <Panel title="Terms and consents">
      {empty ? (
        <p className="text-sm text-charcoal/55">No records.</p>
      ) : (
        <ul className="space-y-1.5 text-sm text-charcoal/80">
          {data.acceptances.map((a) => (
            <li key={a.documentId}>
              Accepted terms v{a.version} · {formatDateTime(a.acceptedAt)} ·{" "}
              <span className="text-charcoal/55">
                {LEGAL_SOURCE_LABELS[a.source] ?? a.source}
                {a.confirmedMinimumAge !== null && ` · confirmed ${a.confirmedMinimumAge}+`}
              </span>
            </li>
          ))}
          {data.acknowledgements.map((a) => (
            <li key={a.documentId}>
              Shown privacy notice v{a.version} · {formatDateTime(a.acknowledgedAt)} ·{" "}
              <span className="text-charcoal/55">{LEGAL_SOURCE_LABELS[a.source] ?? a.source}</span>
            </li>
          ))}
          {data.consents.map((c) => (
            <li key={c.id}>
              Consent to {c.purpose.replace(/_/g, " ")} · given {formatDateTime(c.grantedAt)}
              {c.noticeVersion !== null && ` under notice v${c.noticeVersion}`}
              {c.withdrawnAt && ` · withdrawn ${formatDateTime(c.withdrawnAt)}`}
            </li>
          ))}
        </ul>
      )}
    </Panel>
  );
}
