import type { Sex, Species } from "@/types";
import type { GuestContact, GuestPet } from "@/api/guest";
/**
 * "Your details & your pet" — the state behind `GuestDetailsForm` (STATUS
 * §3-G). The rules are the API's (`GuestValidators`): this file only says
 * which boxes are empty (`guestProblems`), and where the server's paths land
 * (`GUEST_SERVER_FIELDS`) when the step is checked or sent.
 */

export interface GuestDetails {
  name: string;
  email: string;
  phone: string;
  petName: string;
  species: Species;
  breed: string;
  sex: Sex;
  dob: string;
  weightLbs: string;
  allergies: string;
  behaviorNotes: string;
  saveAccount: boolean;
}

export const EMPTY_GUEST: GuestDetails = {
  name: "",
  email: "",
  phone: "",
  petName: "",
  species: "dog",
  breed: "",
  sex: "male",
  dob: "",
  weightLbs: "",
  allergies: "",
  behaviorNotes: "",
  // Unticked: an account is something the guest asks for, not something to untick.
  saveAccount: false,
};

type FieldKey = keyof GuestDetails;
export type GuestErrors = Partial<Record<FieldKey, string>>;

export function todayKey(): string {
  const d = new Date();
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, "0")}-${String(d.getDate()).padStart(2, "0")}`;
}

/**
 * The required boxes still empty, by field — a hint that needs no round
 * trip (VALIDATION_PLAN.md V6). Whether an email or a phone number is shaped
 * right, a birthday is in the past or a weight is whole pounds is the
 * server's to say, when the step is checked.
 */
export function guestProblems(d: GuestDetails): GuestErrors {
  const e: GuestErrors = {};
  if (!d.name.trim()) e.name = "What should we call you?";
  if (!d.email.trim()) e.email = "Enter a valid email.";
  if (!d.phone.trim()) e.phone = "Add a phone number so they can reach you.";
  if (!d.petName.trim()) e.petName = "Give your pet a name.";
  if (!d.dob) e.dob = "Add their date of birth — a guess is fine.";
  if (d.weightLbs.trim() === "") e.weightLbs = "Add their weight in pounds.";
  return e;
}

export function toGuestContact(d: GuestDetails): GuestContact {
  return { name: d.name.trim(), email: d.email.trim(), phone: d.phone.trim() };
}

export function toGuestPet(d: GuestDetails): GuestPet {
  const allergies = d.allergies
    .split(",")
    .map((a) => a.trim())
    .filter(Boolean);
  return {
    name: d.petName.trim(),
    species: d.species,
    breed: d.breed.trim(),
    sex: d.sex,
    dob: d.dob,
    weightLbs: Number(d.weightLbs),
    allergies,
    behaviorNotes: d.behaviorNotes.trim() || undefined,
  };
}

/** Where the guest request's paths land on this form. */
export const GUEST_SERVER_FIELDS: Record<string, FieldKey> = {
  "guest.name": "name",
  "guest.email": "email",
  "guest.phone": "phone",
  "pet.name": "petName",
  "pet.species": "species",
  "pet.breed": "breed",
  "pet.sex": "sex",
  "pet.dob": "dob",
  "pet.weightLbs": "weightLbs",
  "pet.behaviorNotes": "behaviorNotes",
  "pet.allergies": "allergies",
};

/** The form's fields, for `serverProblems`. */
export const GUEST_FIELDS = Object.keys(EMPTY_GUEST) as FieldKey[];
