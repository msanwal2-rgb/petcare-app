import { useCallback, useEffect, useState } from "react";
import { Link, useLocation } from "react-router";
import { toast } from "sonner";
import { ApiError } from "@/api/_client";
import {
  getMyLegal,
  LEGAL_KIND_LABELS,
  LEGAL_KIND_PATHS,
  respondLegal,
  TERMS_REQUIRED_EVENT,
  type PendingLegal,
} from "@/api/legal";
import { useSession } from "@/store/session";
import { Button } from "@/components/ui/Button";
import { errorMessage } from "@/lib/serverErrors";

/**
 * The update prompt (GDPR_PLAN.md Phase 2). When a new version of the terms
 * or the privacy notice is in effect and the signed-in person has not
 * accepted (acknowledged) it, this asks — once per version: a version they
 * already answered is never shown again (the server keeps the record).
 *
 * "Not now" closes it. Reading, cancelling and every privacy right keep
 * working; starting something new (a booking, an order…) is refused by the
 * API with <c>terms_required</c> until the new terms are accepted, and that
 * refusal opens this again (the API client fires {@link TERMS_REQUIRED_EVENT}).
 */
export function LegalUpdatePrompt() {
  const { currentUser, hasHydrated } = useSession();
  const { pathname } = useLocation();
  const [pending, setPending] = useState<PendingLegal[]>([]);
  const [minimumAge, setMinimumAge] = useState(18);
  const [open, setOpen] = useState(false);
  const [accepted, setAccepted] = useState(false);
  const [ageConfirmed, setAgeConfirmed] = useState(false);
  const [saving, setSaving] = useState(false);
  const [problem, setProblem] = useState<string | null>(null);

  const load = useCallback(async () => {
    try {
      const status = await getMyLegal();
      setPending(status.pending);
      setMinimumAge(status.minimumAge);
      setOpen(status.pending.length > 0);
      setAccepted(false);
      setAgeConfirmed(false);
      setProblem(null);
    } catch {
      /* Signed out meanwhile, or the API is down: nothing to ask. */
    }
  }, []);

  const userId = hasHydrated ? currentUser?.id : undefined;
  useEffect(() => {
    // Asks the API once per signed-in person; the answer is set when it arrives.
    // eslint-disable-next-line react-hooks/set-state-in-effect
    if (userId) void load();
  }, [userId, load]);

  useEffect(() => {
    const reopen = () => void load();
    window.addEventListener(TERMS_REQUIRED_EVENT, reopen);
    return () => window.removeEventListener(TERMS_REQUIRED_EVENT, reopen);
  }, [load]);

  // The documents open in their own pages; this waits while one is read.
  if (!userId || !open || pending.length === 0 || pathname.startsWith("/legal/")) return null;

  const terms = pending.find((p) => p.action === "accept");
  const notice = pending.find((p) => p.action === "acknowledge");
  const needsAge = terms?.needsAgeConfirmation ?? false;
  const ready = (!terms || accepted) && (!needsAge || ageConfirmed);

  async function respond() {
    if (!ready) {
      setProblem(terms && !accepted ? "Tick the box to accept the new terms." : `Please confirm you are ${minimumAge} or over.`);
      return;
    }
    setSaving(true);
    try {
      const status = await respondLegal({
        termsId: terms?.documentId,
        noticeId: notice?.documentId,
        ageConfirmed: needsAge ? ageConfirmed : undefined,
      });
      setPending(status.pending);
      setOpen(status.pending.length > 0);
      toast.success(terms ? "Thanks — you've accepted the new terms." : "Thanks for reading the update.");
    } catch (e) {
      if (e instanceof ApiError && e.details?.code === "documents_changed") {
        toast.error(e.message);
        await load();
      } else {
        setProblem(errorMessage(e, "Couldn't save that. Try again."));
      }
    } finally {
      setSaving(false);
    }
  }

  return (
    <div className="fixed inset-0 z-50 flex items-end justify-center bg-ink/40 p-4 sm:items-center" role="presentation">
      <div
        role="dialog"
        aria-modal="true"
        aria-labelledby="legal-update-title"
        className="w-full max-w-lg rounded-2xl border border-mist bg-white p-6 shadow-xl"
      >
        <h2 id="legal-update-title" className="text-lg font-semibold text-ink">
          {pending.some((p) => p.isUpdate) ? "We've updated our documents" : "Before you continue"}
        </h2>

        <ul className="mt-4 space-y-4 text-sm text-charcoal/80">
          {pending.map((p) => (
            <li key={p.documentId}>
              <p className="font-medium text-ink">
                {LEGAL_KIND_LABELS[p.kind]}, version {p.version}{" "}
                <Link
                  to={LEGAL_KIND_PATHS[p.kind]}
                  target="_blank"
                  className="text-xs font-medium text-leash hover:underline"
                >
                  Read it
                </Link>
              </p>
              {p.changeSummary && <p className="mt-0.5 text-charcoal/70">{p.changeSummary}</p>}
              {p.legalReview === "pending" && (
                <p className="mt-0.5 text-xs text-charcoal/50">Draft — pending legal review.</p>
              )}
              {p.action === "acknowledge" && (
                <p className="mt-0.5 text-xs text-charcoal/60">
                  This tells you how we use your information. It is not asking for your consent.
                </p>
              )}
            </li>
          ))}
        </ul>

        {terms && (
          <label className="mt-5 flex items-start gap-2.5 text-sm text-charcoal/80">
            <input
              type="checkbox"
              className="mt-0.5 h-4 w-4 accent-leash"
              checked={accepted}
              onChange={(e) => {
                setAccepted(e.target.checked);
                setProblem(null);
              }}
            />
            <span>I accept the terms of service, version {terms.version}.</span>
          </label>
        )}
        {needsAge && (
          <label className="mt-2.5 flex items-start gap-2.5 text-sm text-charcoal/80">
            <input
              type="checkbox"
              className="mt-0.5 h-4 w-4 accent-leash"
              checked={ageConfirmed}
              onChange={(e) => {
                setAgeConfirmed(e.target.checked);
                setProblem(null);
              }}
            />
            <span>I am {minimumAge} or older.</span>
          </label>
        )}

        {terms && (
          <p className="mt-3 text-xs text-charcoal/60">
            Until you accept, you can still see and manage everything you already have — including{" "}
            <Link to="/account/data" className="text-leash hover:underline" onClick={() => setOpen(false)}>
              your data
            </Link>{" "}
            — but not start new bookings or orders. You can also delete your account instead.
          </p>
        )}

        {problem && (
          <p role="alert" className="mt-3 text-xs text-leash">
            {problem}
          </p>
        )}

        <div className="mt-6 flex items-center justify-end gap-2">
          <Button variant="ghost" onClick={() => setOpen(false)} disabled={saving}>
            Not now
          </Button>
          <Button variant="cta" onClick={respond} disabled={saving}>
            {saving ? "Saving…" : terms ? "Accept and continue" : "Got it"}
          </Button>
        </div>
      </div>
    </div>
  );
}
