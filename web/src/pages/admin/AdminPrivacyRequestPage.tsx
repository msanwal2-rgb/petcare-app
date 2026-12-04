import { Link, useParams } from "react-router";
import { useState } from "react";
import { toast } from "sonner";
import {
  actOnPrivacyRequest,
  exportForRequest,
  getPrivacyRequest,
  IDENTITY_LABELS,
  OBJECTABLE_PURPOSES,
  PRIVACY_CHANNEL_LABELS,
  PRIVACY_STATUS_LABELS,
  PRIVACY_STATUS_TONES,
  PRIVACY_TYPE_LABELS,
  type AdminPrivacyAction,
  type AdminPrivacyRequest,
  type ExportFormat,
} from "@/api/privacy";
import { blockersOf, type ErasureBlocker } from "@/api/erasure";
import { useAsync } from "@/hooks/useAsync";
import { useSession } from "@/store/session";
import { ApiError } from "@/api/_client";
import { AdminShell } from "@/components/admin/AdminShell";
import { EmptyState } from "@/components/EmptyState";
import { Button } from "@/components/ui/Button";
import { Field, Select, Textarea } from "@/components/ui/Field";
import { Panel } from "@/components/ui/Panel";
import { Skeleton } from "@/components/ui/Skeleton";
import { StatusBadge } from "@/components/ui/StatusBadge";
import { formatDate, formatDateTime } from "@/lib/utils";

/** What completing does, said before the button is pressed. */
const COMPLETE_EFFECT: Record<AdminPrivacyRequest["type"], string> = {
  access: "Makes a copy of their data downloadable from their account for 7 days, and tells them.",
  portability: "Makes their portable data downloadable from their account for 7 days, and tells them.",
  rectification: "Records what you corrected and tells them. Make the correction first.",
  erasure: "Deletes the account and its data now, through the same job as their own request. It can’t be undone.",
  restriction: "Restricts the account: we keep the data, and leave them out of anything not needed to serve them.",
  objection: "Stops the use they objected to, from now on.",
};

/**
 * One privacy request (GDPR_PLAN.md Phase 4). Opening it is audited. The
 * steps run in order: check who is asking, then answer — within the month,
 * or extend it once with a reason the person is told.
 */
export default function AdminPrivacyRequestPage() {
  const { id = "" } = useParams<{ id: string }>();
  const { currentUser } = useSession();
  const [denied, setDenied] = useState(false);
  const [busy, setBusy] = useState(false);
  const [reason, setReason] = useState("");
  const [outcome, setOutcome] = useState("");
  const [purpose, setPurpose] = useState("P14");
  const [blockers, setBlockers] = useState<ErasureBlocker[]>([]);

  const { data: request, loading, reload } = useAsync(async () => {
    if (!currentUser) return null;
    try {
      return await getPrivacyRequest(id);
    } catch (e) {
      if (e instanceof ApiError && e.status === 403) {
        setDenied(true);
        return null;
      }
      if (e instanceof ApiError && e.status === 404) return null;
      throw e;
    }
  }, [currentUser?.id, id]);

  async function act(action: AdminPrivacyAction, extra: { reason?: string; outcome?: string; purpose?: string } = {}) {
    setBusy(true);
    try {
      await actOnPrivacyRequest(id, action, extra);
      setReason("");
      setOutcome("");
      setBlockers([]);
      reload();
    } catch (e) {
      const found = blockersOf(e);
      if (found.length > 0) setBlockers(found);
      toast.error("That didn’t work", { description: e instanceof ApiError ? e.message : undefined });
    } finally {
      setBusy(false);
    }
  }

  async function download(format: ExportFormat) {
    setBusy(true);
    try {
      await exportForRequest(id, format);
    } catch (e) {
      toast.error("No download", { description: e instanceof ApiError ? e.message : undefined });
    } finally {
      setBusy(false);
    }
  }

  const open = request?.status === "open";
  const verified = request?.identityStatus === "verified";
  const isExport = request?.type === "access" || request?.type === "portability";

  return (
    <AdminShell
      title={request ? PRIVACY_TYPE_LABELS[request.type] : "Privacy request"}
      lede={request ? `Request ${request.id}` : undefined}
      denied={denied}
      loading={loading && !request}
      action={
        <Link to="/dashboard/admin/privacy" className="text-sm text-charcoal/60 hover:text-ink hover:underline">
          All requests
        </Link>
      }
    >
      {loading && !request ? (
        <Skeleton className="h-64 w-full rounded-2xl" />
      ) : !request ? (
        <EmptyState title="Request not found" description="It may have been mistyped." />
      ) : (
        <div className="grid gap-5 lg:grid-cols-[1fr_340px]">
          <div className="space-y-5">
            <Panel
              title="The request"
              action={<StatusBadge tone={PRIVACY_STATUS_TONES[request.status]} label={PRIVACY_STATUS_LABELS[request.status]} />}
            >
              <dl className="grid grid-cols-[auto_1fr] gap-x-4 gap-y-1.5 text-sm">
                <dt className="text-charcoal/60">From</dt>
                <dd className="text-ink">
                  {request.userId ? (
                    <Link to={`/dashboard/admin/users/${request.userId}`} className="hover:underline">
                      {request.userName}
                    </Link>
                  ) : (
                    "No account matched"
                  )}
                </dd>
                <dt className="text-charcoal/60">Reply to</dt>
                <dd className="break-all text-ink">{request.contactEmail || request.userEmail || "—"}</dd>
                <dt className="text-charcoal/60">Came by</dt>
                <dd className="text-ink">{PRIVACY_CHANNEL_LABELS[request.channel]}</dd>
                <dt className="text-charcoal/60">Received</dt>
                <dd className="text-ink">{formatDateTime(request.receivedAt)}</dd>
                <dt className="text-charcoal/60">Due</dt>
                <dd className={request.overdue ? "font-medium text-leash" : "text-ink"}>
                  {formatDate(request.dueAt)}
                  {request.overdue && " — overdue"}
                  {request.extendedAt && ` (extended: ${request.extensionReason})`}
                </dd>
                <dt className="text-charcoal/60">Identity</dt>
                <dd className="text-ink">{IDENTITY_LABELS[request.identityStatus]}</dd>
                <dt className="text-charcoal/60">Assigned</dt>
                <dd className="text-ink">{request.assignedName ?? "Nobody yet"}</dd>
              </dl>
              {request.details && (
                <p className="mt-4 whitespace-pre-wrap rounded-xl bg-fog px-3 py-2 text-sm text-charcoal/80">
                  {request.details}
                </p>
              )}
              {request.status !== "open" && (
                <p className="mt-4 text-sm text-charcoal/80">
                  <span className="font-medium text-ink">Answered {request.respondedAt && formatDateTime(request.respondedAt)}:</span>{" "}
                  {request.outcome}
                </p>
              )}
            </Panel>

            {request.userId && (request.restrictedAt || request.objectedTo.length > 0) && (
              <Panel title="The account now">
                {request.restrictedAt && (
                  <div className="flex flex-wrap items-center justify-between gap-2 text-sm">
                    <span>Restricted since {formatDate(request.restrictedAt)}</span>
                    {request.type === "restriction" && (
                      <Button variant="outline" size="sm" disabled={busy} onClick={() => act("lift_restriction")}>
                        Lift restriction
                      </Button>
                    )}
                  </div>
                )}
                {request.objectedTo.length > 0 && (
                  <p className="mt-2 text-sm">
                    Objected to: {request.objectedTo.map((p) => OBJECTABLE_PURPOSES[p] ?? p).join("; ")}
                  </p>
                )}
              </Panel>
            )}
          </div>

          <div className="space-y-5">
            {open && (
              <Panel title="1. Who is asking">
                <p className="text-sm text-charcoal/70">
                  {request.channel === "self_service"
                    ? "Signed in to their account."
                    : "Check it’s them before answering: write back to the account’s address, or ask for something only they would know."}
                </p>
                <div className="mt-3 flex flex-wrap gap-2">
                  <Button variant="outline" size="sm" disabled={busy || verified} onClick={() => act("verify_identity")}>
                    It’s them
                  </Button>
                  <Button variant="ghost" size="sm" disabled={busy} onClick={() => act("identity_failed")}>
                    Couldn’t verify
                  </Button>
                  {!request.assignedTo && (
                    <Button variant="ghost" size="sm" disabled={busy} onClick={() => act("assign")}>
                      Take it
                    </Button>
                  )}
                </div>
              </Panel>
            )}

            {isExport && request.userId && verified && (
              <Panel title="Their data">
                <p className="text-sm text-charcoal/70">To send to them yourself. Every download is recorded.</p>
                <div className="mt-3 flex gap-2">
                  {request.type === "access" && (
                    <Button variant="outline" size="sm" disabled={busy} onClick={() => download("html")}>
                      Page
                    </Button>
                  )}
                  <Button variant="outline" size="sm" disabled={busy} onClick={() => download("json")}>
                    JSON
                  </Button>
                </div>
              </Panel>
            )}

            {open && (
              <Panel title="2. Answer">
                <p className="text-sm text-charcoal/70">{COMPLETE_EFFECT[request.type]}</p>
                {request.type === "objection" && (
                  <Field label="Uphold for" htmlFor="purpose" className="mt-3">
                    <Select id="purpose" value={purpose} onChange={(e) => setPurpose(e.target.value)}>
                      {Object.entries(OBJECTABLE_PURPOSES).map(([pid, label]) => (
                        <option key={pid} value={pid}>
                          {label}
                        </option>
                      ))}
                    </Select>
                  </Field>
                )}
                <Field label="What you tell them" htmlFor="outcome" hint="Optional for most" className="mt-3">
                  <Textarea id="outcome" value={outcome} onChange={(e) => setOutcome(e.target.value)} maxLength={2000} />
                </Field>
                {blockers.length > 0 && (
                  <ul className="mt-3 space-y-1 rounded-xl bg-fog px-3 py-2 text-xs text-charcoal/80">
                    {blockers.map((b) => (
                      <li key={b.kind}>{b.message}</li>
                    ))}
                    <li className="font-medium text-ink">Give a reason below to delete anyway.</li>
                  </ul>
                )}
                <Button
                  variant="cta"
                  className="mt-3 w-full"
                  disabled={busy || !verified}
                  onClick={() => {
                    if (request.type === "erasure" && !window.confirm("Delete this account and its data now? This can’t be undone.")) return;
                    act("complete", {
                      outcome: outcome.trim() || undefined,
                      purpose: request.type === "objection" ? purpose : undefined,
                      reason: blockers.length > 0 ? reason.trim() || undefined : undefined,
                    });
                  }}
                >
                  Complete
                </Button>
                {!verified && <p className="mt-2 text-xs text-charcoal/60">Check who is asking first.</p>}
              </Panel>
            )}

            {open && (
              <Panel title="Or">
                <Field label="Reason" htmlFor="reason" hint="The person is told it">
                  <Textarea id="reason" value={reason} onChange={(e) => setReason(e.target.value)} maxLength={1000} />
                </Field>
                <div className="mt-3 flex flex-wrap gap-2">
                  {!request.extendedAt && (
                    <Button variant="outline" size="sm" disabled={busy || !reason.trim()} onClick={() => act("extend", { reason: reason.trim() })}>
                      Extend by two months
                    </Button>
                  )}
                  <Button variant="ghost" size="sm" disabled={busy || !reason.trim()} onClick={() => act("refuse", { reason: reason.trim() })}>
                    Refuse
                  </Button>
                </div>
              </Panel>
            )}
          </div>
        </div>
      )}
    </AdminShell>
  );
}
