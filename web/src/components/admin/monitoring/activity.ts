/**
 * Words for the activity log (STATUS §3-MON, Phase 3), shared by the
 * timeline, the Activity tab's filters and the user page's section.
 */

export const CATEGORY_LABEL: Record<string, string> = {
  auth: "Sign-in",
  booking: "Booking",
  appointment: "Vet visit",
  availability: "Availability",
  profile: "Profile",
  pet: "Pet",
  order: "Store",
  membership: "Leash Plus",
  adoption: "Adoption",
  message: "Message",
  review: "Review",
  admin: "Staff",
};

export const ROLE_LABEL: Record<string, string> = {
  owner: "Owner",
  caretaker: "Caretaker",
  vet: "Vet",
  shelter: "Shelter",
  staff: "Staff",
  guest: "Guest",
  system: "System",
};

export function sourceLabel(source: string): string {
  return source === "ios" ? "iOS" : source.charAt(0).toUpperCase() + source.slice(1);
}

/** What a row can narrow the log to: a person, or a target. */
export type ActivityFilterChange = Partial<Record<"userId" | "targetType" | "targetId" | "action", string>>;
