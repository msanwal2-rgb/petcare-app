import { Link } from "react-router";
import { useState } from "react";
import type { ActivityEvent } from "@/api/monitoring";
import { cn } from "@/lib/utils";
import { CATEGORY_LABEL, ROLE_LABEL, sourceLabel, type ActivityFilterChange } from "./activity";

/**
 * The activity log as a timeline (STATUS §3-MON, Phase 3): grouped by day,
 * newest first, one line per action. A row opens to show everything recorded
 * with it. Used by the Activity tab and the admin user page's section.
 *
 * Targets link only where an admin can actually open them: an order (the
 * fulfilment view) and a user (the console). Bookings, appointments and pets
 * are pages for the people involved, so for those the target filters the log
 * to "everything about this booking" instead.
 */

const TIME = new Intl.DateTimeFormat(undefined, { hour: "numeric", minute: "2-digit" });
const DAY = new Intl.DateTimeFormat(undefined, { weekday: "long", month: "long", day: "numeric", year: "numeric" });

/** One quiet tint per category, so a busy day scans by kind. Text stays ink for contrast. */
const CATEGORY_TINT: Record<string, string> = {
  auth: "bg-fog text-charcoal border-mist",
  booking: "bg-[#2a78d6]/10 text-[#1f5ca6] border-[#2a78d6]/25",
  appointment: "bg-[#2F6F5E]/10 text-[#215144] border-[#2F6F5E]/30",
  availability: "bg-[#2F6F5E]/10 text-[#215144] border-[#2F6F5E]/30",
  profile: "bg-fog text-charcoal border-mist",
  pet: "bg-marigold/15 text-[#7a5310] border-marigold/40",
  order: "bg-[#6b4fbb]/10 text-[#4f3a8c] border-[#6b4fbb]/25",
  membership: "bg-[#6b4fbb]/10 text-[#4f3a8c] border-[#6b4fbb]/25",
  adoption: "bg-marigold/15 text-[#7a5310] border-marigold/40",
  message: "bg-fog text-charcoal border-mist",
  review: "bg-fog text-charcoal border-mist",
  admin: "bg-ink/10 text-ink border-ink/25",
};

const TARGET_NOUN: Record<string, string> = {
  booking: "booking",
  appointment: "visit",
  pet: "pet",
  medical_record: "health record",
  order: "order",
  user: "account",
  subscription: "membership",
  adoption_application: "application",
  adoption_listing: "listing",
  caretaker_profile: "caretaker profile",
  vet_profile: "vet profile",
  shelter_profile: "shelter profile",
  payment: "payment",
  error_group: "error",
  setting: "settings",
};

function dayKey(iso: string): string {
  const d = new Date(iso);
  return `${d.getFullYear()}-${d.getMonth()}-${d.getDate()}`;
}

function dayHeading(iso: string): string {
  const d = new Date(iso);
  const today = new Date();
  const yesterday = new Date(today.getFullYear(), today.getMonth(), today.getDate() - 1);
  if (dayKey(iso) === dayKey(today.toISOString())) return "Today";
  if (dayKey(iso) === dayKey(yesterday.toISOString())) return "Yesterday";
  return DAY.format(d);
}

function metadataValue(value: unknown): string {
  if (value === null || value === undefined) return "—";
  if (Array.isArray(value)) return value.length === 0 ? "none" : value.join(", ");
  if (typeof value === "object") return JSON.stringify(value);
  return String(value);
}

function Target({ event, onFilter }: { event: ActivityEvent; onFilter?: (change: ActivityFilterChange) => void }) {
  if (!event.targetType || !event.targetId) return null;
  // Generated ids (p_a403b6ff-…) are long; the chip shows the start, the detail the rest.
  const id = event.targetId.length > 14 ? `${event.targetId.slice(0, 12)}…` : event.targetId;
  const noun = TARGET_NOUN[event.targetType] ?? event.targetType.replace(/_/g, " ");
  const chip = "inline-flex items-center rounded-full border border-mist bg-white px-2 py-0.5 font-mono text-[11px] text-charcoal/70";

  if (event.targetType === "order") {
    return (
      <Link to={`/store/orders/${event.targetId}`} className={cn(chip, "hover:border-ink/30 hover:text-ink")} onClick={(e) => e.stopPropagation()}>
        order {id} →
      </Link>
    );
  }
  if (event.targetType === "user") {
    return (
      <Link to={`/dashboard/admin/users/${event.targetId}`} className={cn(chip, "hover:border-ink/30 hover:text-ink")} onClick={(e) => e.stopPropagation()}>
        account {id} →
      </Link>
    );
  }
  if (!onFilter) return <span className={chip} title={event.targetId}>{noun} {id}</span>;
  return (
    <button
      type="button"
      className={cn(chip, "hover:border-ink/30 hover:text-ink")}
      title={`Show everything about this ${noun} (${event.targetId})`}
      onClick={(e) => {
        e.stopPropagation();
        onFilter({ targetType: event.targetType, targetId: event.targetId });
      }}
    >
      {noun} {id}
    </button>
  );
}

function Person({ label, person, onFilter }: {
  label: string;
  person: ActivityEvent["actor"];
  onFilter?: (change: ActivityFilterChange) => void;
}) {
  return (
    <div className="min-w-0">
      <dt className="text-charcoal/55">{label}</dt>
      <dd className="text-ink">
        {person ? (
          <span className="flex flex-wrap items-baseline gap-x-2">
            <Link to={`/dashboard/admin/users/${person.id}`} className="hover:underline">
              {person.name || person.id}
            </Link>
            <span className="break-all font-mono text-[11px] text-charcoal/55">{person.email || person.id}</span>
            {onFilter && (
              <button type="button" className="text-[11px] text-leash hover:underline" onClick={() => onFilter({ userId: person.id })}>
                their activity
              </button>
            )}
          </span>
        ) : (
          <span className="text-charcoal/55">{label === "By" ? "Leash (the system)" : "—"}</span>
        )}
      </dd>
    </div>
  );
}

function Detail({ event, onFilter }: { event: ActivityEvent; onFilter?: (change: ActivityFilterChange) => void }) {
  const meta = Object.entries(event.metadata ?? {});
  const fields: [string, string][] = [
    ["When", new Date(event.occurredAt).toLocaleString()],
    ["Action", event.action],
    ["Acting as", ROLE_LABEL[event.actorRole] ?? event.actorRole],
    ["Target", event.targetType ? `${event.targetType} ${event.targetId}` : "—"],
    ["IP address", event.ip ?? "—"],
    ["Source", sourceLabel(event.source)],
    ["Request id", event.requestId || "—"],
  ];

  return (
    <div className="border-t border-mist/70 px-4 py-3 text-xs">
      <dl className="grid gap-x-6 gap-y-2 sm:grid-cols-2">
        <Person label="By" person={event.actor} onFilter={onFilter} />
        <Person label="To" person={event.subject} onFilter={onFilter} />
        {fields.map(([label, value]) => (
          <div key={label} className="min-w-0">
            <dt className="text-charcoal/55">{label}</dt>
            <dd className="break-all font-mono text-ink">{value}</dd>
          </div>
        ))}
      </dl>
      {meta.length > 0 && (
        <div className="mt-3">
          <p className="text-charcoal/55">Details</p>
          <dl className="mt-1 grid gap-x-6 gap-y-1 rounded-xl bg-white/70 p-2.5 sm:grid-cols-2">
            {meta.map(([key, value]) => (
              <div key={key} className="flex min-w-0 gap-2">
                <dt className="shrink-0 font-mono text-charcoal/55">{key}</dt>
                <dd className="min-w-0 break-all font-mono text-ink">{metadataValue(value)}</dd>
              </div>
            ))}
          </dl>
        </div>
      )}
    </div>
  );
}

export function ActivityTimeline({
  items,
  onFilter,
}: {
  items: ActivityEvent[];
  /** Narrow the log from a row: a user, or a target. Absent on the user page's short list. */
  onFilter?: (change: ActivityFilterChange) => void;
}) {
  const [open, setOpen] = useState<number | null>(null);

  const days: { key: string; heading: string; events: ActivityEvent[] }[] = [];
  for (const event of items) {
    const key = dayKey(event.occurredAt);
    const last = days[days.length - 1];
    if (last && last.key === key) last.events.push(event);
    else days.push({ key, heading: dayHeading(event.occurredAt), events: [event] });
  }

  return (
    <div className="space-y-5">
      {days.map((day) => (
        <section key={day.key} aria-label={day.heading}>
          <h3 className="mb-2 font-mono text-[11px] uppercase tracking-widest text-charcoal/55">{day.heading}</h3>
          <ol className="overflow-hidden rounded-2xl border border-mist bg-white">
            {day.events.map((event) => {
              const expanded = open === event.id;
              return (
                <li key={event.id} className={cn("border-t border-mist/60 first:border-t-0", expanded && "bg-fog/50")}>
                  {/* The whole row toggles; the summary is the button, so the
                      target chip beside it can be a link of its own. */}
                  <div
                    onClick={() => setOpen(expanded ? null : event.id)}
                    className="grid w-full cursor-pointer grid-cols-[3.75rem_1fr] gap-x-3 px-4 py-3 text-left transition-colors hover:bg-fog/60 sm:grid-cols-[4.5rem_8.5rem_1fr]"
                  >
                    <span className="pt-0.5 font-mono text-xs text-charcoal/60">{TIME.format(new Date(event.occurredAt))}</span>
                    <span className="hidden sm:block">
                      <span
                        className={cn(
                          "inline-flex max-w-full items-center truncate rounded-full border px-2 py-0.5 text-[11px] font-medium",
                          CATEGORY_TINT[event.category] ?? CATEGORY_TINT.auth,
                        )}
                      >
                        {CATEGORY_LABEL[event.category] ?? event.category}
                      </span>
                    </span>
                    <div className="min-w-0">
                      <button
                        type="button"
                        aria-expanded={expanded}
                        onClick={(e) => {
                          e.stopPropagation();
                          setOpen(expanded ? null : event.id);
                        }}
                        className="block text-left text-sm text-ink hover:underline"
                      >
                        {event.summary}
                      </button>
                      <span className="mt-1 flex flex-wrap items-center gap-x-2 gap-y-1 text-[11px] text-charcoal/55">
                        <span
                          className={cn(
                            "inline-flex items-center rounded-full border px-1.5 py-px text-[10px] font-medium sm:hidden",
                            CATEGORY_TINT[event.category] ?? CATEGORY_TINT.auth,
                          )}
                        >
                          {CATEGORY_LABEL[event.category] ?? event.category}
                        </span>
                        <span>{event.label}</span>
                        <span aria-hidden>·</span>
                        <span>{ROLE_LABEL[event.actorRole] ?? event.actorRole}</span>
                        <Target event={event} onFilter={onFilter} />
                      </span>
                    </div>
                  </div>
                  {expanded && <Detail event={event} onFilter={onFilter} />}
                </li>
              );
            })}
          </ol>
        </section>
      ))}
    </div>
  );
}
