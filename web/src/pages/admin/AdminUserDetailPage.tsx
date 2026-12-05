import { Link, useParams } from "react-router";
import { useState } from "react";
import { toast } from "sonner";
import type { StaffRole, UserRole } from "@/types";
import {
  cancelUserErasure,
  deleteUser,
  getAdminUser,
  getUserErasure,
  reactivateUser,
  setStaffRoles,
  setUserRoles,
  setUserVerified,
  signOutUser,
  suspendUser,
} from "@/api/admin";
import { blockersOf, ERASURE_SOURCE_LABELS, ERASURE_STATUS_LABELS } from "@/api/erasure";
import { useAsync } from "@/hooks/useAsync";
import { useSession } from "@/store/session";
import { ApiError } from "@/api/_client";
import { AdminShell } from "@/components/admin/AdminShell";
import { holdsRole } from "@/lib/staff";
import { Panel, Stat } from "@/components/ui/Panel";
import { StatusBadge } from "@/components/ui/StatusBadge";
import { Button } from "@/components/ui/Button";
import { ToggleChips, toggleValue } from "@/components/ui/ToggleChips";
import { EmptyState } from "@/components/EmptyState";
import { UserActivity } from "@/components/admin/monitoring/UserActivity";
import { UserLegalRecords } from "@/components/admin/legal/UserLegalRecords";
import { StaffAccessPanel } from "@/components/admin/StaffAccessPanel";
import { BLUR_DATA_URL } from "@/lib/photos";
import {
  ACCOUNT_STATUS_LABELS,
  ACCOUNT_STATUS_TONE,
  ROLE_LABELS,
  ROLE_OPTIONS,
  STAFF_ROLE_LABELS,
  STAFF_ROLE_OPTIONS,
  formatCents,
  formatDate,
  formatDateTime,
} from "@/lib/utils";

/**
 * One account, and everything support is likely to be asked about it.
 *
 * The actions are deliberately blunt and individually confirmed rather than a
 * form with a Save button: "suspend this person" and "change their name" should
 * not be the same gesture, and an admin console where a mis-click saves five
 * fields at once is how accidents happen.
 */
export default function AdminUserDetailPage() {
  const { id = "" } = useParams<{ id: string }>();
  const { currentUser } = useSession();
  const [denied, setDenied] = useState(false);
  const [busy, setBusy] = useState(false);

  const canAdmin = holdsRole(currentUser?.staffRoles, "admin");
  const isSelf = currentUser?.id === id;

  const { data: user, loading, reload } = useAsync(async () => {
    if (!currentUser) return null;
    try {
      return await getAdminUser(id);
    } catch (e) {
      if (e instanceof ApiError && e.status === 403) {
        setDenied(true);
        return null;
      }
      if (e instanceof ApiError && e.status === 404) return null;
      throw e;
    }
  }, [currentUser?.id, id]);

  // The latest deletion job, if there ever was one. Support and up may see it;
  // anyone else gets nothing here rather than an error.
  const { data: erasure, reload: reloadErasure } = useAsync(async () => {
    if (!currentUser) return null;
    try {
      return await getUserErasure(id);
    } catch {
      return null;
    }
  }, [currentUser?.id, id]);

  /**
   * Deleting is refused while the person has live work (bookings, paid orders,
   * a running subscription…). The refusal lists it; an admin can go ahead with
   * a reason, which is kept in the audit log.
   */
  async function erase(email: string) {
    if (
      !window.confirm(
        `Delete ${email}?\n\nTheir name, email, phone, photo and sign-in are erased; their pets, messages, reviews, profiles and listings go; the IP addresses in their history are cleared. Orders and payments stay for the law, and bookings, visits and adoptions stay for the other party, shown as "Deleted account".\n\nThis cannot be undone.`
      )
    )
      return;
    setBusy(true);
    try {
      await deleteUser(id);
      toast.success("Account deleted");
    } catch (e) {
      const blockers = blockersOf(e);
      if (blockers.length === 0) {
        toast.error("That didn't work", { description: e instanceof Error ? e.message : undefined });
        return;
      }
      const reason = window.prompt(
        `This account still has:\n\n${blockers.map((b) => `• ${b.message}`).join("\n")}\n\nDeleting it anyway leaves the other people involved to be handled by hand. Give the reason; it is recorded in the audit log.`
      );
      if (!reason || reason.trim().length < 3) return;
      try {
        await deleteUser(id, reason.trim());
        toast.success("Account deleted");
      } catch (again) {
        toast.error("That didn't work", { description: again instanceof Error ? again.message : undefined });
      }
    } finally {
      setBusy(false);
      reload();
      reloadErasure();
    }
  }

  /** Every mutation goes through here: one busy flag, one toast pair, one reload. */
  async function run(label: string, fn: () => Promise<unknown>) {
    setBusy(true);
    try {
      await fn();
      toast.success(label);
      reload();
      reloadErasure();
    } catch (e) {
      toast.error("That didn't work", {
        description: e instanceof Error ? e.message : undefined,
      });
    } finally {
      setBusy(false);
    }
  }

  return (
    <AdminShell
      title={user?.name ?? "Account"}
      lede={user?.email}
      denied={denied}
      loading={loading}
      action={
        <Link
          to="/dashboard/admin/users"
          className="text-sm text-charcoal/55 hover:text-ink hover:underline"
        >
          ← All users
        </Link>
      }
    >
      {!user ? (
        <EmptyState
          title="No such account"
          description="It may have been deleted, or the id is wrong."
          actionLabel="Back to users"
          actionHref="/dashboard/admin/users"
        />
      ) : (
        <div className="space-y-6">
          {/* Identity */}
          <div className="flex flex-wrap items-center gap-4 rounded-2xl border border-mist bg-white p-5">
            <span className="relative h-16 w-16 shrink-0 overflow-hidden rounded-full bg-fog">
              {user.avatarUrl && (
                <img
                  src={user.avatarUrl}
                  alt=""
                  width={64}
                  height={64}
                  loading="lazy"
                  decoding="async"
                  style={{ backgroundImage: `url("${BLUR_DATA_URL}")`, backgroundSize: "cover" }}
                  className="absolute inset-0 h-full w-full object-cover"
                />
              )}
            </span>
            <div className="min-w-0 flex-1">
              <div className="flex flex-wrap items-center gap-2">
                <h2 className="text-lg font-semibold text-ink">{user.name}</h2>
                <StatusBadge
                  tone={ACCOUNT_STATUS_TONE[user.status]}
                  label={ACCOUNT_STATUS_LABELS[user.status]}
                />
                <StatusBadge
                  tone={user.verified ? "done" : "pending"}
                  label={user.verified ? "Email verified" : "Email unverified"}
                />
              </div>
              <p className="mt-1 text-sm text-charcoal/70">
                {user.email}
                {user.phone && ` · ${user.phone}`}
              </p>
              <p className="mt-0.5 font-mono text-xs text-charcoal/50">
                {user.id} · joined {formatDate(user.createdAt)}
                {user.lastLoginAt && ` · last seen ${formatDate(user.lastLoginAt)}`}
              </p>
              <p className="mt-0.5 font-mono text-[10px] uppercase text-charcoal/45">
                signs in with{" "}
                {user.authMethods.length > 0
                  ? user.authMethods.join(" · ")
                  : "nothing (reset link only)"}
              </p>
            </div>
          </div>

          {user.status === "suspended" && user.suspendedReason && (
            <p className="rounded-xl border border-leash/30 bg-leash/5 px-4 py-3 text-sm text-charcoal">
              <strong className="font-medium">Suspended</strong>
              {user.suspendedAt && ` on ${formatDate(user.suspendedAt)}`} —{" "}
              {user.suspendedReason}
            </p>
          )}

          {/* Activity */}
          <div className="grid grid-cols-2 gap-3 sm:grid-cols-5">
            <Stat label="Pets" value={String(user.counts.pets)} />
            <Stat label="Bookings" value={String(user.counts.bookings)} />
            <Stat label="Appointments" value={String(user.counts.appointments)} />
            <Stat label="Orders" value={String(user.counts.orders)} />
            <Stat label="Unread" value={String(user.counts.unreadNotifications)} />
          </div>

          <div className="grid gap-4 lg:grid-cols-2">
            {/* Marketplace roles */}
            <Panel title="Marketplace roles">
              <p className="mb-3 text-xs text-charcoal/60">
                What this account does on Leash. Customers choose these
                themselves during onboarding; changing them here is for fixing
                mistakes.
              </p>
              <ToggleChips
                label={(r) => ROLE_LABELS[r]}
                size="sm"
                options={ROLE_OPTIONS}
                selected={user.roles}
                onToggle={(r: UserRole) =>
                  run("Roles updated", () =>
                    setUserRoles(id, toggleValue(user.roles, r))
                  )
                }
              />
            </Panel>

            {/* Staff access */}
            <Panel title="Staff access">
              {!canAdmin ? (
                <p className="text-sm text-charcoal/55">
                  Only an administrator can change staff access.
                </p>
              ) : isSelf ? (
                <p className="text-sm text-charcoal/55">
                  You can&apos;t change your own staff access. Ask another
                  administrator.
                </p>
              ) : (
                <>
                  <p className="mb-3 text-xs text-charcoal/60">
                    What this account may do <em>to</em> Leash. An administrator
                    holds every one of these implicitly.
                  </p>
                  <ToggleChips
                    label={(r) => STAFF_ROLE_LABELS[r]}
                    size="sm"
                    options={STAFF_ROLE_OPTIONS}
                    selected={user.staffRoles}
                    onToggle={(r: StaffRole) =>
                      run("Staff access updated", () =>
                        setStaffRoles(id, toggleValue(user.staffRoles, r))
                      )
                    }
                  />
                </>
              )}
            </Panel>

            {/* Professional profiles */}
            {(user.caretakerProfile || user.vetProfile) && (
              <Panel title="Professional profile">
                {user.caretakerProfile && (
                  <p className="text-sm text-charcoal/70">
                    Caretaker · background check{" "}
                    <strong className="font-medium text-ink">
                      {user.caretakerProfile.backgroundCheckStatus}
                    </strong>{" "}
                    · {user.caretakerProfile.rating.toFixed(1)}★ from{" "}
                    {user.caretakerProfile.reviewCount} reviews
                  </p>
                )}
                {user.vetProfile && (
                  <p className="mt-1 text-sm text-charcoal/70">
                    Vet · {user.vetProfile.clinicName} · licence{" "}
                    <span className="font-mono">
                      {user.vetProfile.licenseNumber || "—"}
                    </span>{" "}
                    ({user.vetProfile.licenseState || "—"})
                  </p>
                )}
              </Panel>
            )}

            {/* Recent orders */}
            <Panel title="Recent orders">
              {user.recentOrders.length === 0 ? (
                <p className="text-sm text-charcoal/55">No orders yet.</p>
              ) : (
                <ul className="space-y-2">
                  {user.recentOrders.map((o) => (
                    <li key={o.id}>
                      <Link
                        to={`/store/orders/${o.id}`}
                        className="flex flex-wrap items-center justify-between gap-2 rounded-xl border border-mist px-3 py-2 transition-colors hover:border-ink/40"
                      >
                        <span className="font-mono text-xs text-ink">{o.id}</span>
                        <span className="text-xs capitalize text-charcoal/60">
                          {o.status.replace(/_/g, " ")} · {o.paymentStatus}
                        </span>
                        <span className="font-mono text-xs text-ink">
                          {formatCents(o.totalCents)}
                        </span>
                      </Link>
                    </li>
                  ))}
                </ul>
              )}
            </Panel>
          </div>

          {/* Actions */}
          <Panel title="Account actions">
            <div className="flex flex-wrap gap-2">
              <Button
                size="sm"
                variant="outline"
                disabled={busy}
                onClick={() =>
                  run(
                    user.verified ? "Marked unverified" : "Marked verified",
                    () => setUserVerified(id, !user.verified)
                  )
                }
              >
                {user.verified ? "Mark unverified" : "Mark verified"}
              </Button>

              <Button
                size="sm"
                variant="outline"
                disabled={busy || isSelf}
                onClick={() =>
                  run("Signed out everywhere", () => signOutUser(id))
                }
              >
                Sign out everywhere
              </Button>

              {user.status === "restricted_for_erasure" || user.status === "deleted" ? null : user.status === "suspended" ? (
                <Button
                  size="sm"
                  variant="primary"
                  disabled={busy}
                  onClick={() => run("Account reactivated", () => reactivateUser(id))}
                >
                  Reactivate
                </Button>
              ) : (
                <Button
                  size="sm"
                  variant="outline"
                  disabled={busy || isSelf}
                  onClick={() => {
                    const reason = window.prompt(
                      "Why is this account being suspended? The reason is recorded in the audit log."
                    );
                    if (!reason || reason.trim().length < 3) return;
                    run("Account suspended", () => suspendUser(id, reason.trim()));
                  }}
                >
                  Suspend
                </Button>
              )}

              {canAdmin && user.status !== "deleted" && (
                <Button
                  size="sm"
                  variant="ghost"
                  disabled={busy || isSelf}
                  onClick={() => void erase(user.email)}
                  className="text-leash hover:text-leash-hover"
                >
                  Delete account
                </Button>
              )}
            </div>

            {isSelf && (
              <p className="mt-3 text-xs text-charcoal/55">
                Some actions are disabled because this is your own account.
              </p>
            )}
          </Panel>

          {erasure && (
            <Panel
              title="Deletion"
              action={
                canAdmin && erasure.status === "scheduled" ? (
                  <Button
                    size="sm"
                    variant="outline"
                    disabled={busy}
                    onClick={() => {
                      if (!window.confirm("Cancel this deletion and give the account back?")) return;
                      run("Deletion cancelled", () => cancelUserErasure(id));
                    }}
                  >
                    Cancel deletion
                  </Button>
                ) : undefined
              }
            >
              <dl className="grid gap-x-6 gap-y-2 text-sm sm:grid-cols-2">
                <div>
                  <dt className="text-xs text-charcoal/55">Status</dt>
                  <dd className="text-ink">{ERASURE_STATUS_LABELS[erasure.status]}</dd>
                </div>
                <div>
                  <dt className="text-xs text-charcoal/55">Asked for by</dt>
                  <dd className="text-ink">{ERASURE_SOURCE_LABELS[erasure.source]}</dd>
                </div>
                <div>
                  <dt className="text-xs text-charcoal/55">Requested</dt>
                  <dd className="text-ink">{formatDateTime(erasure.requestedAt)}</dd>
                </div>
                <div>
                  <dt className="text-xs text-charcoal/55">
                    {erasure.completedAt ? "Completed" : erasure.cancelledAt ? "Cancelled" : "Due"}
                  </dt>
                  <dd className="text-ink">
                    {formatDateTime(erasure.completedAt ?? erasure.cancelledAt ?? erasure.dueAt)}
                  </dd>
                </div>
                <div>
                  <dt className="text-xs text-charcoal/55">Steps</dt>
                  <dd className="text-ink">
                    {erasure.steps.filter((s) => s.status === "done").length} of {erasure.steps.length} done
                  </dd>
                </div>
                {erasure.lastError && (
                  <div>
                    <dt className="text-xs text-charcoal/55">Last error</dt>
                    <dd className="font-mono text-xs text-leash">{erasure.lastError}</dd>
                  </div>
                )}
              </dl>
            </Panel>
          )}

          {holdsRole(currentUser?.staffRoles, "privacy") && <UserLegalRecords userId={id} />}

          {/* Admin only, like the rest of monitoring; the API re-checks. */}
          {canAdmin && <UserActivity userId={id} />}

          {/* Staff access records (GDPR_PLAN.md Phase 6): admin only; the API re-checks. */}
          {canAdmin && <StaffAccessPanel subjectUserId={id} />}
          {canAdmin && user.staffRoles.length > 0 && <StaffAccessPanel actorUserId={id} />}
        </div>
      )}
    </AdminShell>
  );
}
