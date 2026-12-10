import type { ActionState } from "@/types";

/**
 * What the person may do to a record, as the server says (VALIDATION_PLAN.md
 * V3, V6).
 *
 * Bookings, vet appointments, orders, adoption applications and pets carry
 * `actions`, worked out per caller by the same code that accepts or refuses
 * the write. A button shows when its action is allowed; nothing here reads a
 * status to decide. A record read without `actions` (staff reading an order,
 * a vet reading a pet) offers nothing.
 */
export function can(action: ActionState | undefined): boolean {
  return action?.allowed === true;
}

/**
 * Ask before a cancellation the server warns about; say nothing otherwise.
 * Returns whether to go ahead.
 *
 * The warning is the late-cancellation one (REQUIREMENTS.md C14): the
 * engagement starts within `hours`, or has started. Cancelling stays free and
 * allowed — the server decides when to warn and for how many hours, so the
 * web and the apps warn alike.
 */
export function confirmCancel(action: ActionState | undefined, otherParty: string): boolean {
  const warning = action?.warning;
  if (warning?.code !== "late_cancellation") return true;
  return window.confirm(
    `This starts in less than ${warning.hours} hours.\n\n` +
      `${otherParty} may already have set the time aside, and it is hard to fill at short notice. ` +
      "Cancelling is still free.\n\nCancel anyway?",
  );
}
