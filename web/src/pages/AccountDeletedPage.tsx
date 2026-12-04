import { useEffect } from "react";
import { useLocation } from "react-router";
import { useSession } from "@/store/session";
import { ButtonLink } from "@/components/ui/Button";
import { formatDate } from "@/lib/utils";

/**
 * Where the delete-account form lands. Signed out by then: what it shows comes
 * from the navigation's state, not from the API.
 */
export default function AccountDeletedPage() {
  const state = (useLocation().state ?? {}) as { status?: string; dueAt?: string };
  const scheduled = state.status === "scheduled";

  // The server ended the session when it accepted the request.
  useEffect(() => useSession.getState().logout(), []);

  // Never "deleted" unless it is: a job waiting on the payment provider or the
  // email says so, and one that is still being worked says that (Phase 3, 3.10).
  const [title, body] = scheduled
    ? [
        "Your account will be deleted",
        `It will be deleted on ${state.dueAt ? formatDate(state.dueAt) : "the date in our email"}. ` +
          "You have been signed out, and your profile is hidden. Changed your mind? Use the link in the email we sent you.",
      ]
    : state.status === "completed"
      ? ["Your account has been deleted", "Thank you for using Leash. We have sent a last email to confirm it."]
      : state.status === "pending_external"
        ? [
            "Your data in Leash is erased",
            "Removal from our payment provider is in progress. We will email you when it is finished.",
          ]
        : [
            "Your account is being deleted",
            "You have been signed out and your profile is hidden. We will email you when it is finished.",
          ];

  return (
    <div className="mx-auto flex w-full max-w-md flex-1 flex-col justify-center px-4 py-16 text-center sm:px-6">
      <h1 className="text-2xl font-semibold text-ink">{title}</h1>
      <p className="mt-2 text-sm text-charcoal/60">{body}</p>
      <ButtonLink to="/" variant="outline" className="mt-6">
        Back to Leash
      </ButtonLink>
    </div>
  );
}
