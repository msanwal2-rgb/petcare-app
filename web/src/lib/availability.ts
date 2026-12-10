import type { AvailabilityDay } from "@/types";
import { addDays, addMonths, dayKey, startOfDay, startOfMonth, PLANNING_MONTHS } from "./calendar";

/**
 * Calendar helpers for the availability editor and the booking forms:
 * sorting, the planning horizon, what a save sends, the browser's offset.
 *
 * **No rule lives here** (VALIDATION_PLAN.md V6). Whether a day's hours can be
 * published (`AvailabilityDayValidator`) and whether a request falls inside
 * them (`PublishedHours`) are the server's: the editor and the booking forms
 * send a check and show its answer.
 */

export type Slot = { start: string; end: string };

/** Sorted by start, so a day reads in order whatever order it was typed. */
export function sortSlots(slots: Slot[]): Slot[] {
  return [...slots].sort((a, b) => (a.start < b.start ? -1 : a.start > b.start ? 1 : 0));
}

/** The last day anyone can publish: the end of the planning horizon. */
export function lastPlannableDay(now: Date = new Date()): string {
  return dayKey(addDays(addMonths(startOfMonth(now), PLANNING_MONTHS + 1), -1));
}

/**
 * Every date from today for `weeks` weeks that falls on one of `weekdays`
 * (0 = Sunday), inside the planning horizon.
 */
export function weeklyDates(weekdays: number[], weeks: number, now: Date = new Date()): string[] {
  const last = lastPlannableDay(now);
  const start = startOfDay(now);
  const out: string[] = [];
  for (let i = 0; i < weeks * 7; i++) {
    const d = addDays(start, i);
    const key = dayKey(d);
    if (key > last) break;
    if (weekdays.includes(d.getDay())) out.push(key);
  }
  return out;
}

/**
 * What a save sends: every day from today on, in date order. Days already
 * past are dropped — owners cannot book them, and keeping them would let a
 * calendar grow past the API's bound over the years.
 */
export function toPayload(days: Map<string, Slot[]>, now: Date = new Date()): AvailabilityDay[] {
  const today = dayKey(now);
  return [...days.entries()]
    .filter(([date]) => date >= today)
    .sort(([a], [b]) => (a < b ? -1 : 1))
    .map(([date, slots]) => ({ date, slots: sortSlots(slots) }));
}

/** A stable fingerprint of what would be saved — for "unsaved changes". */
export function fingerprint(days: Map<string, Slot[]>, now: Date = new Date()): string {
  return JSON.stringify(toPayload(days, now));
}

export function toMap(availability: AvailabilityDay[]): Map<string, Slot[]> {
  return new Map(availability.map((d) => [d.date, d.slots]));
}

/** The browser's offset from UTC at that instant, in minutes — what the API wants as `utcOffsetMinutes`. */
export function utcOffsetMinutesAt(iso: string): number {
  // getTimezoneOffset is UTC − local; the API wants local − UTC. `|| 0` keeps
  // UTC itself from being sent as −0.
  return -new Date(iso).getTimezoneOffset() || 0;
}

/** A sensible next set of hours after the last one: an hour later, an hour long. */
export function nextSlot(slots: Slot[]): Slot {
  const last = sortSlots(slots).at(-1);
  if (!last) return { start: "09:00", end: "17:00" };
  const [h, m] = last.end.split(":").map(Number);
  const startH = Math.min(h + 1, 22);
  const pad = (n: number) => String(n).padStart(2, "0");
  return { start: `${pad(startH)}:${pad(m)}`, end: `${pad(Math.min(startH + 1, 23))}:${pad(m)}` };
}
