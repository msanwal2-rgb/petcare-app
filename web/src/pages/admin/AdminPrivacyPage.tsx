import { Link, useNavigate } from "react-router";
import { useState } from "react";
import { toast } from "sonner";
import {
  getPrivacyRegister,
  IDENTITY_LABELS,
  PRIVACY_CHANNEL_LABELS,
  PRIVACY_STATUS_LABELS,
  PRIVACY_STATUS_TONES,
  PRIVACY_TYPE_LABELS,
  recordPrivacyRequest,
  type PrivacyChannel,
  type PrivacyRequestStatus,
  type PrivacyRequestType,
} from "@/api/privacy";
import { useAsync } from "@/hooks/useAsync";
import { useSession } from "@/store/session";
import { ApiError } from "@/api/_client";
import { AdminShell } from "@/components/admin/AdminShell";
import { EmptyState } from "@/components/EmptyState";
import { Button } from "@/components/ui/Button";
import { Field, Input, Select, Textarea } from "@/components/ui/Field";
import { Panel } from "@/components/ui/Panel";
import { SelectFilter } from "@/components/ui/SelectFilter";
import { Skeleton } from "@/components/ui/Skeleton";
import { StatusBadge } from "@/components/ui/StatusBadge";
import { cn, formatDate, formatDateTime } from "@/lib/utils";
import { errorMessage } from "@/lib/serverErrors";

const PAGE_SIZE = 50;
const STATUS_OPTIONS = ["open", "completed", "refused", "withdrawn"] as const;
const TYPE_OPTIONS = ["access", "portability", "rectification", "erasure", "restriction", "objection"] as const;
const STAFF_CHANNELS = ["email", "phone", "post", "in_person"] as const;

/**
 * The privacy request register (GDPR_PLAN.md Phase 4): every request a person
 * has made about their data, from their account or by any other channel.
 * What is still owed comes first, the most overdue at the top: the law gives
 * a month (Art. 12(3)).
 */
export default function AdminPrivacyPage() {
  const { currentUser } = useSession();
  const [denied, setDenied] = useState(false);
  const [status, setStatus] = useState("");
  const [type, setType] = useState("");
  const [page, setPage] = useState(1);
  const [recording, setRecording] = useState(false);

  const { data, loading } = useAsync(async () => {
    if (!currentUser) return null;
    try {
      return await getPrivacyRegister({
        status: (status || undefined) as PrivacyRequestStatus | undefined,
        type: (type || undefined) as PrivacyRequestType | undefined,
        page,
        limit: PAGE_SIZE,
      });
    } catch (e) {
      if (e instanceof ApiError && e.status === 403) {
        setDenied(true);
        return null;
      }
      throw e;
    }
  }, [currentUser?.id, status, type, page]);

  const pages = Math.ceil((data?.total ?? 0) / PAGE_SIZE);

  return (
    <AdminShell
      title="Privacy requests"
      lede="People asking about their data. Answer within a month of receipt; open the request to act."
      denied={denied}
      action={
        <Button variant="outline" size="sm" onClick={() => setRecording((r) => !r)}>
          {recording ? "Close" : "Record a request"}
        </Button>
      }
    >
      {recording && <RecordForm onCancel={() => setRecording(false)} />}

      <div className="mb-5 flex flex-wrap items-end gap-3">
        <div className="w-48">
          <SelectFilter
            id="privacy-status"
            label="Status"
            anyLabel="Any status"
            options={STATUS_OPTIONS}
            optionLabel={(s) => PRIVACY_STATUS_LABELS[s]}
            value={status}
            onChange={(v) => {
              setStatus(v);
              setPage(1);
            }}
          />
        </div>
        <div className="w-56">
          <SelectFilter
            id="privacy-type"
            label="Asking for"
            anyLabel="Anything"
            options={TYPE_OPTIONS}
            optionLabel={(t) => PRIVACY_TYPE_LABELS[t]}
            value={type}
            onChange={(v) => {
              setType(v);
              setPage(1);
            }}
          />
        </div>
        {data && (
          <p className="pb-2.5 font-mono text-sm text-charcoal/60">
            {data.openCount} open
            {data.overdueCount > 0 && <span className="text-leash"> · {data.overdueCount} overdue</span>}
          </p>
        )}
      </div>

      {loading ? (
        <div className="space-y-2">
          {Array.from({ length: 6 }).map((_, i) => (
            <Skeleton key={i} className="h-16 w-full rounded-xl" />
          ))}
        </div>
      ) : (data?.items.length ?? 0) === 0 ? (
        <EmptyState title="No requests" description="Requests people make about their data appear here." />
      ) : (
        <>
          <ul className="space-y-2">
            {data!.items.map((r) => (
              <li key={r.id}>
                <Link
                  to={`/dashboard/admin/privacy/${r.id}`}
                  className={cn(
                    "flex flex-wrap items-center gap-x-4 gap-y-1 rounded-xl border bg-white px-3 py-2.5 hover:border-ink/40",
                    r.overdue ? "border-leash/50" : "border-mist",
                  )}
                >
                  <span className="min-w-0 flex-1">
                    <span className="block text-sm font-medium text-ink">{PRIVACY_TYPE_LABELS[r.type]}</span>
                    <span className="block text-xs text-charcoal/60">
                      {r.userName ?? (r.contactEmail || "Unknown")} · {PRIVACY_CHANNEL_LABELS[r.channel]} · received{" "}
                      {formatDateTime(r.receivedAt)}
                    </span>
                  </span>
                  <span className="text-xs text-charcoal/60">{IDENTITY_LABELS[r.identityStatus]}</span>
                  {r.status === "open" && (
                    <span className={cn("font-mono text-xs", r.overdue ? "text-leash" : "text-charcoal/60")}>
                      {r.overdue ? "Overdue since " : "Due "}
                      {formatDate(r.dueAt)}
                    </span>
                  )}
                  <StatusBadge tone={PRIVACY_STATUS_TONES[r.status]} label={PRIVACY_STATUS_LABELS[r.status]} />
                </Link>
              </li>
            ))}
          </ul>
          {pages > 1 && (
            <div className="mt-6 flex items-center justify-center gap-3">
              <Button variant="outline" size="sm" disabled={page <= 1} onClick={() => setPage((p) => p - 1)}>
                Previous
              </Button>
              <span className="font-mono text-xs text-charcoal/55">
                {page} / {pages}
              </span>
              <Button variant="outline" size="sm" disabled={page >= pages} onClick={() => setPage((p) => p + 1)}>
                Next
              </Button>
            </div>
          )}
        </>
      )}
    </AdminShell>
  );
}

/** A request that came by email, phone, post or in person. The clock runs from when it was received. */
function RecordForm({ onCancel }: { onCancel: () => void }) {
  const navigate = useNavigate();
  const [type, setType] = useState<PrivacyRequestType>("access");
  const [channel, setChannel] = useState<Exclude<PrivacyChannel, "self_service">>("email");
  const [userId, setUserId] = useState("");
  const [contactEmail, setContactEmail] = useState("");
  const [receivedOn, setReceivedOn] = useState(new Date().toISOString().slice(0, 10));
  const [details, setDetails] = useState("");
  const [busy, setBusy] = useState(false);

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setBusy(true);
    try {
      const today = new Date().toISOString().slice(0, 10);
      const created = await recordPrivacyRequest({
        type,
        channel,
        userId: userId.trim() || undefined,
        contactEmail: contactEmail.trim() || undefined,
        details: details.trim() || undefined,
        // Today means now; an earlier day means that day's start, so the deadline is not later than it should be.
        receivedAt: receivedOn === today ? undefined : `${receivedOn}T00:00:00.000Z`,
      });
      navigate(`/dashboard/admin/privacy/${created.id}`);
    } catch (err) {
      toast.error("The request wasn’t recorded", { description: errorMessage(err) });
    } finally {
      setBusy(false);
    }
  }

  return (
    <Panel title="Record a request" className="mb-6">
      <form onSubmit={submit} className="grid gap-3 sm:grid-cols-2">
        <Field label="Asking for" htmlFor="rec-type">
          <Select id="rec-type" value={type} onChange={(e) => setType(e.target.value as PrivacyRequestType)}>
            {TYPE_OPTIONS.map((t) => (
              <option key={t} value={t}>
                {PRIVACY_TYPE_LABELS[t]}
              </option>
            ))}
          </Select>
        </Field>
        <Field label="Came by" htmlFor="rec-channel">
          <Select
            id="rec-channel"
            value={channel}
            onChange={(e) => setChannel(e.target.value as Exclude<PrivacyChannel, "self_service">)}
          >
            {STAFF_CHANNELS.map((c) => (
              <option key={c} value={c}>
                {PRIVACY_CHANNEL_LABELS[c]}
              </option>
            ))}
          </Select>
        </Field>
        <Field label="Account (user id)" htmlFor="rec-user" hint="If you can match one">
          <Input id="rec-user" value={userId} onChange={(e) => setUserId(e.target.value)} placeholder="u7" />
        </Field>
        <Field label="Reply to" htmlFor="rec-email" hint="Needed without an account">
          <Input
            id="rec-email"
            type="email"
            value={contactEmail}
            onChange={(e) => setContactEmail(e.target.value)}
            placeholder="name@example.com"
          />
        </Field>
        <Field label="Received on" htmlFor="rec-date">
          <Input
            id="rec-date"
            type="date"
            value={receivedOn}
            max={new Date().toISOString().slice(0, 10)}
            onChange={(e) => setReceivedOn(e.target.value)}
          />
        </Field>
        <Field label="What they asked" htmlFor="rec-details" className="sm:col-span-2">
          <Textarea id="rec-details" value={details} onChange={(e) => setDetails(e.target.value)} maxLength={4000} />
        </Field>
        <div className="flex gap-2 sm:col-span-2">
          <Button type="submit" variant="primary" disabled={busy || (!userId.trim() && !contactEmail.trim())}>
            {busy ? "Recording…" : "Record"}
          </Button>
          <Button type="button" variant="ghost" onClick={onCancel}>
            Cancel
          </Button>
        </div>
      </form>
    </Panel>
  );
}
