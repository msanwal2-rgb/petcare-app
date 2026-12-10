import type { OrderStatus } from "@/types";

/**
 * Order lifecycle facts for words and pictures: the support page's policy
 * copy and the tracking leash. A mirror of `Leash.Core/Services/Delivery.cs`.
 *
 * **Nothing here decides a button.** Whether an order can be cancelled or paid
 * now is the server's `order.actions` (VALIDATION_PLAN.md V6); this file only
 * lets the support page quote the window in words. If `Delivery.cs` changes,
 * change this with it, or the policy page will describe a window the server no
 * longer keeps.
 */

/** Statuses a customer may still cancel from, for the policy copy. Once it is with the carrier, the answer is a refund. */
export const CUSTOMER_CANCELLABLE: OrderStatus[] = [
  "pending_payment",
  "paid",
  "processing",
  "packed",
];

/** The happy path, in order, starting from a settled payment. */
export const JOURNEY: OrderStatus[] = [
  "paid",
  "processing",
  "packed",
  "shipped",
  "out_for_delivery",
  "delivered",
];

/**
 * How long after being placed an order reaches each stage — the server's
 * `Delivery.Schedule`, which the fulfilment job walks. Read by the support
 * page, so the timings it quotes are the ones the job actually keeps.
 */
export const FULFILMENT_SCHEDULE: { status: OrderStatus; afterHours: number }[] = [
  { status: "processing", afterHours: 1 },
  { status: "packed", afterHours: 6 },
  { status: "shipped", afterHours: 24 },
  { status: "out_for_delivery", afterHours: 48 },
  { status: "delivered", afterHours: 60 },
];

/** Hours after placement at which cancellation stops being possible. */
export function hoursUntilUncancellable(): number {
  const firstUncancellable = FULFILMENT_SCHEDULE.find(
    (stage) => !CUSTOMER_CANCELLABLE.includes(stage.status),
  );
  return firstUncancellable?.afterHours ?? Infinity;
}
