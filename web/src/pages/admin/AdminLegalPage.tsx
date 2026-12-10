import { useState } from "react";
import { Link, useNavigate } from "react-router";
import { toast } from "sonner";
import {
  createLegalDraft,
  getAdminLegal,
  getLegalOutstanding,
  LEGAL_KIND_LABELS,
  LEGAL_STATUS_LABELS,
  LEGAL_STATUS_TONES,
  type AdminLegalOutstandingPage,
  type LegalKind,
} from "@/api/legal";
import { ApiError } from "@/api/_client";
import { useAsync } from "@/hooks/useAsync";
import { useSession } from "@/store/session";
import { holdsRole } from "@/lib/staff";
import { AdminShell } from "@/components/admin/AdminShell";
import { Button } from "@/components/ui/Button";
import { Panel } from "@/components/ui/Panel";
import { Skeleton } from "@/components/ui/Skeleton";
import { StatusBadge } from "@/components/ui/StatusBadge";
import { formatDate, formatDateTime } from "@/lib/utils";
import { errorMessage } from "@/lib/serverErrors";

const KINDS: LegalKind[] = ["terms", "privacy_notice", "cookie_policy"];

/**
 * Legal documents (GDPR_PLAN.md Phase 2): every version of the terms, the
 * privacy notice and the cookie policy, who still owes the current ones, and
 * the settings. Privacy staff read; only an admin drafts and publishes, and
 * the API checks that on every call.
 */
export default function AdminLegalPage() {
  const { currentUser } = useSession();
  const navigate = useNavigate();
  const [denied, setDenied] = useState(false);
  const [creating, setCreating] = useState<LegalKind | null>(null);
  const [outstanding, setOutstanding] = useState<AdminLegalOutstandingPage | null>(null);
  const canPublish = holdsRole(currentUser?.staffRoles, "admin");

  const { data, loading } = useAsync(async () => {
    if (!currentUser) return null;
    try {
      return await getAdminLegal();
    } catch (e) {
      if (e instanceof ApiError && e.status === 403) {
        setDenied(true);
        return null;
      }
      throw e;
    }
  }, [currentUser?.id]);

  async function newDraft(kind: LegalKind, fromRepositoryDraft: boolean) {
    setCreating(kind);
    try {
      const draft = await createLegalDraft({ kind, fromRepositoryDraft });
      navigate(`/dashboard/admin/legal/${draft.document.id}`);
    } catch (e) {
      toast.error(errorMessage(e, "Couldn't start a draft"));
      setCreating(null);
    }
  }

  async function showOutstanding(kind: LegalKind) {
    try {
      setOutstanding(await getLegalOutstanding(kind, 0, 100));
    } catch (e) {
      toast.error(errorMessage(e, "Couldn't load the list"));
    }
  }

  return (
    <AdminShell
      title="Legal"
      lede="The terms, privacy notice and cookie policy people are shown. A published version never changes; a new one starts as a draft."
      denied={denied}
    >
      {loading || !data ? (
        <Skeleton className="h-64 w-full rounded-2xl" />
      ) : (
        <div className="space-y-5">
          <p className="rounded-xl border border-marigold/40 bg-marigold/10 px-3 py-2 text-sm text-ink">
            Publish a version as <strong>approved</strong> only when a lawyer has approved that exact text, and
            record who and where. Everything else is published as <strong>pending legal review</strong> and
            says so to everyone who reads it.
          </p>

          <div className="grid gap-5 lg:grid-cols-3">
            {data.outstanding.map((o) => (
              <Panel key={o.kind} title={`${LEGAL_KIND_LABELS[o.kind]} — still owed`}>
                {o.requiredVersion === null ? (
                  <p className="text-sm text-charcoal/70">Nothing published yet: nobody owes anything.</p>
                ) : (
                  <>
                    <p className="font-mono text-2xl font-semibold text-ink">{o.outstanding}</p>
                    <p className="text-xs text-charcoal/60">
                      active accounts have not {o.kind === "terms" ? "accepted" : "been shown"} version{" "}
                      {o.requiredVersion}
                    </p>
                    {o.outstanding > 0 && (
                      <button
                        type="button"
                        onClick={() => showOutstanding(o.kind)}
                        className="mt-2 text-xs font-medium text-leash hover:underline"
                      >
                        Who?
                      </button>
                    )}
                  </>
                )}
              </Panel>
            ))}
            <Panel title="Settings">
              <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1.5 text-sm">
                <dt className="text-charcoal/60">Minimum age</dt>
                <dd className="text-ink">{data.minimumAge}</dd>
                {Object.entries(data.minimumAgeByCountry).map(([country, age]) => (
                  <div key={country} className="contents">
                    <dt className="text-charcoal/60">· in {country}</dt>
                    <dd className="text-ink">{age}</dd>
                  </div>
                ))}
                <dt className="text-charcoal/60">Language</dt>
                <dd className="text-ink">{data.language}</dd>
                {data.consentPurposes.map((p) => (
                  <div key={p.key} className="contents">
                    <dt className="text-charcoal/60">{p.name}</dt>
                    <dd className="text-ink">{p.offered ? "Offered (opt-in)" : "Not offered"}</dd>
                  </div>
                ))}
              </dl>
              <p className="mt-3 text-xs text-charcoal/60">Set in the API's configuration (Legal:*), not here.</p>
            </Panel>
          </div>

          {outstanding && (
            <Panel
              title={`${LEGAL_KIND_LABELS[outstanding.kind]} v${outstanding.requiredVersion}: not yet (${outstanding.total})`}
              action={
                <button type="button" className="text-xs text-charcoal/60 hover:text-ink" onClick={() => setOutstanding(null)}>
                  Close
                </button>
              }
            >
              <ul className="divide-y divide-mist text-sm">
                {outstanding.users.map((u) => (
                  <li key={u.userId} className="flex flex-wrap justify-between gap-2 py-1.5">
                    <Link to={`/dashboard/admin/users/${u.userId}`} className="text-ink hover:underline">
                      {u.name}
                    </Link>
                    <span className="text-xs text-charcoal/60">
                      last signed in {u.lastLoginAt ? formatDate(u.lastLoginAt) : "never"}
                    </span>
                  </li>
                ))}
              </ul>
              {outstanding.total > outstanding.users.length && (
                <p className="mt-2 text-xs text-charcoal/60">The first {outstanding.users.length} are shown.</p>
              )}
            </Panel>
          )}

          {KINDS.map((kind) => {
            const versions = data.documents.filter((d) => d.kind === kind);
            return (
              <Panel
                key={kind}
                title={LEGAL_KIND_LABELS[kind]}
                action={
                  canPublish && (
                    <div className="flex gap-2">
                      <Button size="sm" variant="outline" disabled={creating !== null} onClick={() => newDraft(kind, false)}>
                        New draft
                      </Button>
                      <Button size="sm" variant="ghost" disabled={creating !== null} onClick={() => newDraft(kind, true)}>
                        From repository text
                      </Button>
                    </div>
                  )
                }
              >
                {versions.length === 0 ? (
                  <p className="text-sm text-charcoal/70">No versions yet.</p>
                ) : (
                  <ul className="divide-y divide-mist">
                    {versions.map((d) => (
                      <li key={d.id}>
                        <Link
                          to={`/dashboard/admin/legal/${d.id}`}
                          className="flex flex-wrap items-center gap-x-4 gap-y-1 py-2.5 text-sm hover:bg-fog/60"
                        >
                          <span className="w-16 font-mono text-xs text-ink">{d.version ? `v${d.version}` : "—"}</span>
                          <span className="min-w-0 flex-1 text-ink">
                            {d.title}
                            {d.changeSummary && <span className="block text-xs text-charcoal/60">{d.changeSummary}</span>}
                          </span>
                          <span className="text-xs text-charcoal/60">
                            {d.effectiveAt ? `from ${formatDate(d.effectiveAt)}` : `edited ${formatDateTime(d.updatedAt)}`}
                          </span>
                          {d.version && kind !== "cookie_policy" && (
                            <span className="font-mono text-xs text-charcoal/60" title="Accepted or acknowledged">
                              {d.recorded}
                            </span>
                          )}
                          <StatusBadge
                            tone={d.legalReview === "approved" ? "done" : "pending"}
                            label={d.legalReview === "approved" ? "Approved" : "Pending review"}
                          />
                          <StatusBadge tone={LEGAL_STATUS_TONES[d.status]} label={LEGAL_STATUS_LABELS[d.status]} />
                        </Link>
                      </li>
                    ))}
                  </ul>
                )}
              </Panel>
            );
          })}
        </div>
      )}
    </AdminShell>
  );
}
