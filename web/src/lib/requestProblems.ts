import { ApiError } from "@/api/_client";
import { errorMessage, refusalCode, serverProblems, type FieldMap } from "./serverErrors";
import { formatDateTime } from "./utils";

/**
 * A refused booking or appointment request, sorted onto its form
 * (VALIDATION_PLAN.md V6). The same for the check a step runs before moving on
 * and for the request itself, and for signed-in and guest forms alike.
 *
 * Every rule is the server's: the time's (lead time, the provider's open
 * hours), the provider's (the service, species or format offered) and each
 * field's. The form only decides where each message is shown.
 */
export interface RequestProblems {
  /** Messages on the form's own fields, by field. */
  fields: Record<string, string>;
  /** About the chosen time: too soon, or outside the provider's open hours. */
  when: string | null;
  /** Too soon for a non-member who could book it as a member: offer Leash Plus. */
  offerPlus: boolean;
  /** Anything else, in words, for a toast. */
  other: string | null;
}

/**
 * @param fields the form's field names
 * @param map    server path → field, where they differ
 * @param byCode a refusal code → the field it is about (`service_not_offered`
 *               → `serviceType`)
 */
export function requestProblems(
  error: unknown,
  fields: readonly string[],
  map: FieldMap = {},
  byCode: Record<string, string> = {},
): RequestProblems {
  const none: RequestProblems = { fields: {}, when: null, offerPlus: false, other: null };
  const code = refusalCode(error);

  if (code === "lead_time" && error instanceof ApiError) {
    const earliest = error.details?.earliestAt;
    return {
      ...none,
      when:
        errorMessage(error) +
        (typeof earliest === "string" ? ` The earliest you can ask for is ${formatDateTime(earliest)}.` : ""),
      offerPlus: error.details?.isMember === false,
    };
  }
  if (code === "not_available") return { ...none, when: errorMessage(error) };
  if (code && code in byCode) return { ...none, fields: { [byCode[code]]: errorMessage(error) } };

  const { fields: placed, other } = serverProblems(error, fields, map);
  return { ...none, fields: placed, other };
}
