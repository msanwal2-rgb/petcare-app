import { useState } from "react";
import { Link, useNavigate, useParams } from "react-router";
import { toast } from "sonner";
import {
  deleteLegalDraft,
  getAdminLegalDocument,
  LEGAL_KIND_LABELS,
  LEGAL_STATUS_LABELS,
  LEGAL_STATUS_TONES,
  publishLegal,
  updateLegalDraft,
  type AdminLegalDocument,
  type LegalReview,
} from "@/api/legal";
import { ApiError } from "@/api/_client";
import { useAsync } from "@/hooks/useAsync";
import { useSession } from "@/store/session";
import { holdsRole } from "@/lib/staff";
import { AdminShell } from "@/components/admin/AdminShell";
import { Markdown } from "@/components/legal/Markdown";
import { Button } from "@/components/ui/Button";
import { Field, Input, Textarea } from "@/components/ui/Field";
import { Panel } from "@/components/ui/Panel";
import { Skeleton } from "@/components/ui/Skeleton";
import { StatusBadge } from "@/components/ui/StatusBadge";
import { formatDateTime } from "@/lib/utils";
import { errorMessage } from "@/lib/serverErrors";

/**
 * One version of a legal document (GDPR_PLAN.md Phase 2). A draft is edited,
 * previewed, deleted or published here — by an admin; a published version is
 * shown as it is, because it can never change.
 */
export default function AdminLegalDocumentPage() {
  const { id = "" } = useParams<{ id: string }>();
  const { currentUser } = useSession();
  const [denied, setDenied] = useState(false);
  const canPublish = holdsRole(currentUser?.staffRoles, "admin");

  const { data, loading, reload } = useAsync(async () => {
    if (!currentUser) return null;
    try {
      return await getAdminLegalDocument(id);
    } catch (e) {
      if (e instanceof ApiError && e.status === 403) {
        setDenied(true);
        return null;
      }
      if (e instanceof ApiError && e.status === 404) return null;
      throw e;
    }
  }, [currentUser?.id, id]);

  const doc = data?.document;

  return (
    <AdminShell
      title={doc ? `${LEGAL_KIND_LABELS[doc.kind]}${doc.version ? `, version ${doc.version}` : " — draft"}` : "Legal document"}
      lede={doc?.status === "draft" ? "Not visible to anyone outside the console until it is published." : undefined}
      denied={denied}
      action={
        <Link to="/dashboard/admin/legal" className="text-sm text-charcoal/60 hover:text-ink">
          ← All documents
        </Link>
      }
    >
      {loading ? (
        <Skeleton className="h-96 w-full rounded-2xl" />
      ) : !data || !doc ? (
        <p className="text-sm text-charcoal/70">This document does not exist (a deleted draft?).</p>
      ) : doc.status === "draft" && canPublish ? (
        <DraftEditor key={doc.updatedAt} data={data} onSaved={reload} />
      ) : (
        <div className="grid gap-5 lg:grid-cols-[1fr_18rem]">
          <Panel title="Text">
            <Markdown source={data.body} className="text-sm text-charcoal/90" />
          </Panel>
          <Panel title="Record">
            <dl className="grid grid-cols-[auto_1fr] gap-x-3 gap-y-1.5 text-sm">
              <dt className="text-charcoal/60">Status</dt>
              <dd>
                <StatusBadge tone={LEGAL_STATUS_TONES[doc.status]} label={LEGAL_STATUS_LABELS[doc.status]} />
              </dd>
              <dt className="text-charcoal/60">Legal review</dt>
              <dd className="text-ink">{doc.legalReview === "approved" ? "Approved" : "Pending"}</dd>
              {doc.approvalReference && (
                <>
                  <dt className="text-charcoal/60">Approved by</dt>
                  <dd className="break-words text-ink">{doc.approvalReference}</dd>
                </>
              )}
              <dt className="text-charcoal/60">Change</dt>
              <dd className="text-ink">{doc.materialChange ? "Material: everyone accepts again" : "Correction"}</dd>
              {doc.changeSummary && (
                <>
                  <dt className="text-charcoal/60">Summary</dt>
                  <dd className="text-ink">{doc.changeSummary}</dd>
                </>
              )}
              {doc.effectiveAt && (
                <>
                  <dt className="text-charcoal/60">In effect from</dt>
                  <dd className="text-ink">{formatDateTime(doc.effectiveAt)}</dd>
                </>
              )}
              {doc.publishedAt && (
                <>
                  <dt className="text-charcoal/60">Published</dt>
                  <dd className="text-ink">
                    {formatDateTime(doc.publishedAt)}
                    {doc.publishedByName && ` by ${doc.publishedByName}`}
                  </dd>
                </>
              )}
              <dt className="text-charcoal/60">Drafted</dt>
              <dd className="text-ink">
                {formatDateTime(doc.createdAt)}
                {doc.createdByName && ` by ${doc.createdByName}`}
              </dd>
              {doc.version !== null && doc.kind !== "cookie_policy" && (
                <>
                  <dt className="text-charcoal/60">{doc.kind === "terms" ? "Accepted by" : "Shown to"}</dt>
                  <dd className="font-mono text-ink">{doc.recorded}</dd>
                </>
              )}
            </dl>
          </Panel>
        </div>
      )}
    </AdminShell>
  );
}

function DraftEditor({ data, onSaved }: { data: AdminLegalDocument; onSaved: () => void }) {
  const navigate = useNavigate();
  const doc = data.document;
  const [title, setTitle] = useState(doc.title);
  const [body, setBody] = useState(data.body);
  const [summary, setSummary] = useState(doc.changeSummary);
  const [preview, setPreview] = useState(false);
  const [saving, setSaving] = useState(false);

  const [review, setReview] = useState<LegalReview | null>(null);
  const [reference, setReference] = useState("");
  const [material, setMaterial] = useState(true);
  const [effectiveAt, setEffectiveAt] = useState("");
  const [understood, setUnderstood] = useState(false);

  const dirty = title !== doc.title || body !== data.body || summary !== doc.changeSummary;

  async function save() {
    setSaving(true);
    try {
      await updateLegalDraft(doc.id, { title, body, changeSummary: summary });
      toast.success("Draft saved");
      onSaved();
    } catch (e) {
      toast.error(errorMessage(e, "Couldn't save"));
    } finally {
      setSaving(false);
    }
  }

  async function remove() {
    if (!window.confirm("Delete this draft? It was never published, so nobody has seen it.")) return;
    try {
      await deleteLegalDraft(doc.id);
      toast.success("Draft deleted");
      navigate("/dashboard/admin/legal");
    } catch (e) {
      toast.error(errorMessage(e, "Couldn't delete"));
    }
  }

  async function publish() {
    if (!review) {
      toast.error("Say whether a lawyer approved this text.");
      return;
    }
    setSaving(true);
    try {
      const published = await publishLegal(doc.id, {
        legalReview: review,
        approvalReference: review === "approved" ? reference.trim() : undefined,
        materialChange: material,
        changeSummary: summary.trim() || undefined,
        effectiveAt: effectiveAt ? new Date(effectiveAt).toISOString() : undefined,
      });
      toast.success(`Published as version ${published.document.version}`);
      onSaved();
    } catch (e) {
      toast.error(errorMessage(e, "Couldn't publish"));
      setSaving(false);
    }
  }

  const canSubmit =
    !dirty && !saving && understood && review !== null && (review === "pending" || reference.trim().length > 0);

  return (
    <div className="space-y-5">
      <Panel
        title="Draft"
        action={
          <div className="flex gap-2">
            <Button size="sm" variant="ghost" onClick={() => setPreview((p) => !p)}>
              {preview ? "Edit" : "Preview"}
            </Button>
            <Button size="sm" variant="outline" onClick={remove} disabled={saving}>
              Delete draft
            </Button>
            <Button size="sm" variant="primary" onClick={save} disabled={!dirty || saving}>
              {saving ? "Saving…" : "Save"}
            </Button>
          </div>
        }
      >
        <div className="space-y-4">
          <Field label="Title" htmlFor="title">
            <Input id="title" value={title} maxLength={200} onChange={(e) => setTitle(e.target.value)} />
          </Field>
          <Field label="What changed" htmlFor="summary" hint="Shown to people asked to accept it">
            <Input id="summary" value={summary} maxLength={500} onChange={(e) => setSummary(e.target.value)} />
          </Field>
          {preview ? (
            <div className="rounded-xl border border-mist p-4">
              <Markdown source={body} className="text-sm text-charcoal/90" />
            </div>
          ) : (
            <Field label="Text (Markdown)" htmlFor="body">
              <Textarea id="body" value={body} onChange={(e) => setBody(e.target.value)} className="min-h-[28rem] font-mono text-xs" />
            </Field>
          )}
        </div>
      </Panel>

      <Panel title="Publish">
        <div className="space-y-4 text-sm">
          <fieldset>
            <legend className="mb-1.5 font-medium text-ink">Legal review</legend>
            <label className="flex items-start gap-2.5">
              <input type="radio" name="review" className="mt-0.5 accent-leash" checked={review === "pending"} onChange={() => setReview("pending")} />
              <span>
                <strong>Pending legal review.</strong> Shown to everyone with the banner "DRAFT — PENDING LEGAL REVIEW".
              </span>
            </label>
            <label className="mt-1.5 flex items-start gap-2.5">
              <input type="radio" name="review" className="mt-0.5 accent-leash" checked={review === "approved"} onChange={() => setReview("approved")} />
              <span>
                <strong>Approved by a lawyer.</strong> Only if a qualified lawyer approved this exact text.
              </span>
            </label>
            {review === "approved" && (
              <Field label="Who approved it, and where that is recorded" htmlFor="reference" className="mt-3">
                <Input
                  id="reference"
                  value={reference}
                  maxLength={500}
                  placeholder="Name, firm, date of the approval letter or email"
                  onChange={(e) => setReference(e.target.value)}
                />
              </Field>
            )}
          </fieldset>

          <label className="flex items-start gap-2.5">
            <input type="checkbox" className="mt-0.5 h-4 w-4 accent-leash" checked={material} onChange={(e) => setMaterial(e.target.checked)} />
            <span>
              <strong>Material change.</strong>{" "}
              {doc.kind === "terms"
                ? "Everyone accepts it again before starting anything new."
                : doc.kind === "privacy_notice"
                  ? "Everyone is shown it again."
                  : "Recorded as a new version."}{" "}
              Untick only for a correction (a typo, a broken link) — then say what changed above.
            </span>
          </label>

          <Field label="In effect from" htmlFor="effective" hint="Empty: as soon as it is published">
            <Input id="effective" type="datetime-local" value={effectiveAt} onChange={(e) => setEffectiveAt(e.target.value)} />
          </Field>

          <label className="flex items-start gap-2.5">
            <input type="checkbox" className="mt-0.5 h-4 w-4 accent-leash" checked={understood} onChange={(e) => setUnderstood(e.target.checked)} />
            <span>I understand a published version can never be changed or deleted.</span>
          </label>

          {dirty && <p className="text-xs text-leash">Save the draft before publishing it.</p>}

          <Button variant="cta" onClick={publish} disabled={!canSubmit}>
            {saving ? "Publishing…" : "Publish"}
          </Button>
        </div>
      </Panel>
    </div>
  );
}
