import { useState } from "react";
import { Link, useNavigate } from "react-router";
import { toast } from "sonner";
import {
  blockersOf,
  getErasureOverview,
  requestErasure,
  type ErasureBlocker,
  type ErasureWhen,
} from "@/api/erasure";
import { ApiError } from "@/api/_client";
import { useAsync } from "@/hooks/useAsync";
import { useSession } from "@/store/session";
import { Field, Input } from "@/components/ui/Field";
import { Button } from "@/components/ui/Button";
import { Panel } from "@/components/ui/Panel";
import { Skeleton } from "@/components/ui/Skeleton";
import { cn } from "@/lib/utils";
import { errorMessage } from "@/lib/serverErrors";

/** Where each kind of blocker is dealt with. */
const BLOCKER_LINKS: Record<ErasureBlocker["kind"], string> = {
  booking: "/dashboard",
  appointment: "/dashboard",
  order: "/store/orders",
  subscription: "/account/membership",
  application: "/dashboard",
  refund: "/store/orders",
};

/**
 * Deleting one's own account (GDPR_PLAN.md Phase 3).
 *
 * The page says plainly what goes and what stays, lists anything that has to
 * finish first, and asks for the password (or a fresh sign-in, for an account
 * with none). The server re-checks every one of those; this page only explains.
 */
export default function DeleteAccountPage() {
  const navigate = useNavigate();
  const { currentUser } = useSession();
  const [when, setWhen] = useState<ErasureWhen>("in_7_days");
  const [password, setPassword] = useState("");
  const [busy, setBusy] = useState(false);
  const [refused, setRefused] = useState<ErasureBlocker[] | null>(null);

  const { data: overview, loading, reload } = useAsync(
    () => (currentUser ? getErasureOverview() : Promise.resolve(null)),
    [currentUser?.id],
  );

  const blockers = refused ?? overview?.blockers ?? [];
  const needsPassword = overview?.confirm === "password";
  const canConfirm =
    blockers.length === 0 && (needsPassword ? password.length > 0 : overview?.recentSignIn);

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setBusy(true);
    try {
      const { job } = await requestErasure(when, needsPassword ? password : undefined);
      // The server has already ended every session, this one included. The
      // landing page clears the local copy: clearing it here would let this
      // page's sign-in guard send the browser to /login while that lazy page
      // is still loading.
      navigate("/account/deleted", {
        replace: true,
        state: { status: job.status, dueAt: job.dueAt },
      });
    } catch (err) {
      const found = blockersOf(err);
      if (found.length > 0) {
        setRefused(found);
        return;
      }
      toast.error("Your account was not deleted", {
        description: errorMessage(err),
      });
      if (err instanceof ApiError && err.status === 409) reload();
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className="mx-auto w-full max-w-2xl px-4 py-10 sm:px-6">
      <p className="font-mono text-xs uppercase tracking-widest text-leash">Your account</p>
      <h1 className="mt-1 text-3xl font-semibold tracking-tight text-ink">Delete your account</h1>
      <p className="mt-2 text-sm text-charcoal/70">
        This removes you from Leash. It can’t be undone once it has happened.
      </p>

      <div className="mt-8 space-y-5">
        <Panel title="What is deleted">
          <ul className="list-disc space-y-1 pl-5 text-sm text-charcoal/80">
            <li>Your name, email address, phone number, photo and sign-in details.</li>
            <li>Your pets and their health records, unless a vet visit needs the pet to stay (it is kept with no name or notes).</li>
            <li>What you wrote: messages, reviews, booking notes and the answers on adoption applications.</li>
            <li>Your caretaker, vet or shelter profile, your rates, your availability and your listings.</li>
            <li>Your notifications and the IP addresses in your history.</li>
          </ul>
        </Panel>

        <Panel title="What is kept, and why">
          <ul className="list-disc space-y-1 pl-5 text-sm text-charcoal/80">
            <li>
              Orders and payments, without your delivery notes: the law requires us to keep
              financial records. Only our finance team can see them.
            </li>
            <li>
              Bookings, visits and adoptions, because they are part of the other person’s
              history too. Your name on them becomes “Deleted account”.
            </li>
            <li>The star ratings you gave, without your words.</li>
          </ul>
        </Panel>

        {loading && !overview ? (
          <Skeleton className="h-40 w-full rounded-2xl" />
        ) : blockers.length > 0 ? (
          <Panel title="Finish these first" className="border-leash/40">
            <p className="text-sm text-charcoal/70">
              Someone is relying on these. Once they are finished or cancelled, you can delete
              your account.
            </p>
            <ul className="mt-3 space-y-2">
              {blockers.map((b) => (
                <li
                  key={b.kind}
                  className="flex flex-wrap items-center justify-between gap-2 rounded-xl bg-fog px-3 py-2 text-sm"
                >
                  <span className="text-ink">{b.message}</span>
                  <Link to={BLOCKER_LINKS[b.kind]} className="font-medium text-leash hover:underline">
                    Go there
                  </Link>
                </li>
              ))}
            </ul>
            <Button
              variant="outline"
              size="sm"
              className="mt-4"
              onClick={() => {
                setRefused(null);
                reload();
              }}
            >
              Check again
            </Button>
          </Panel>
        ) : (
          overview && (
            <form onSubmit={submit} className="space-y-5 rounded-2xl border border-mist bg-white p-5">
              <fieldset>
                <legend className="mb-2 text-sm font-semibold text-ink">When</legend>
                <div className="grid gap-2 sm:grid-cols-2">
                  {(
                    [
                      ["in_7_days", "In 7 days", "You can cancel from the link we email you until then. You are signed out now, and your profile is hidden."],
                      ["now", "Now", "Deleted straight away. There is no way back."],
                    ] as const
                  ).map(([value, label, help]) => (
                    <label
                      key={value}
                      className={cn(
                        "cursor-pointer rounded-xl border p-3 text-sm transition-colors",
                        when === value ? "border-ink bg-fog" : "border-mist hover:border-ink/40",
                      )}
                    >
                      <input
                        type="radio"
                        name="when"
                        value={value}
                        checked={when === value}
                        onChange={() => setWhen(value)}
                        className="sr-only"
                      />
                      <span className="font-medium text-ink">{label}</span>
                      <span className="mt-1 block text-xs text-charcoal/60">{help}</span>
                    </label>
                  ))}
                </div>
              </fieldset>

              {needsPassword ? (
                <Field label="Your password" htmlFor="password" hint="To confirm it’s you">
                  <Input
                    id="password"
                    type="password"
                    value={password}
                    onChange={(e) => setPassword(e.target.value)}
                    autoComplete="current-password"
                    required
                  />
                </Field>
              ) : overview.recentSignIn ? (
                <p className="text-sm text-charcoal/70">You signed in a moment ago, so that confirms it’s you.</p>
              ) : (
                <p className="rounded-xl bg-fog px-3 py-2 text-sm text-charcoal/80">
                  Your account has no password, so to confirm it’s you,{" "}
                  <Link to="/login?callbackUrl=/account/delete" className="font-medium text-leash hover:underline">
                    sign in again
                  </Link>{" "}
                  and come straight back.
                </p>
              )}

              <Button type="submit" variant="cta" className="w-full" disabled={busy || !canConfirm}>
                {busy ? "Deleting…" : when === "now" ? "Delete my account now" : "Delete my account in 7 days"}
              </Button>
            </form>
          )
        )}

        <p className="text-center text-sm">
          <Link to="/dashboard" className="text-charcoal/60 hover:text-ink hover:underline">
            Keep my account
          </Link>
        </p>
      </div>
    </div>
  );
}
