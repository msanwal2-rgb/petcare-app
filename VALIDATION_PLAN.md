# Validation on the API — analysis and plan

**Asked for (2026-12-06):** the client wants the API, not the React app, to own
validation, so the mobile app gets it for free instead of rebuilding it.

**Status (2026-12-09):** **all three phases are built**, on branch
`api-validation`: V1, V2 and V5 (§7), V3 and V4 (§8), then V6, the web
switch-over (§9). §6 lists the decisions. Q3 is answered. Q4 is built as
recommended (the late-cancel warning stays a warning, as C14 already says),
but the client hasn't confirmed it. Q1 and Q2 are still open.


---

## 0. The short version (for the client)

- **The API already checks everything it is sent.** Every form submission is
  checked by the server before anything is saved. A mobile app that sends bad
  data today is refused, with the same messages the website gets. Nothing can
  get past the server by skipping the website's checks.
- **What the website does on top of that is the experience:** showing a
  message under the field it belongs to, greying out a button that won't work,
  warning before a late cancellation. Today the website works much of this out
  for itself. A mobile developer would have to copy those rules, and copies
  drift apart. We found places where they already have.
- **The work is to make the server *tell* the app those things as well as
  enforce them.** That covers which field is wrong and why (with a code the app
  can translate), which actions are allowed right now, and the limits behind
  each rule. Then the website is switched over to use only what the server
  tells it, so web and mobile behave the same.
- **Estimate: about 12–17 working days**, in six steps that can each ship on
  their own. None of them breaks the current website.

---

## 1. Where things stand

### 1.1 Enforcement is already server-side (this part is done)

| | |
|---|---|
| Validators | About 70 FluentValidation validators in `API/src/Leash.Core/Validation/`, one or more per request type |
| How they run | Globally, by `Leash.Api/Filters/ValidationActionFilter.cs`, before every action. A controller cannot forget it |
| Coverage | Every request body and query type on every action has a validator, except three admin-only queries (`StatsQuery`, `StaffAccessQuery`, `AdminPrivacyQuery`) and two bool-only bodies (`SetConsentRequest`, `CompleteAdoptionRequest`) |
| Business rules | Enforced in the services, not just in the validators: lead time (`LeadTimeRefusal`), open hours, order-cancel window, state transitions, prices (the server recomputes every total) |
| Error shape | One envelope, `{ error, issues: [{ path, message }] }` (`Http/ApiResults.cs`), with JSON-style paths (`pet.dob`, `items[0].quantity`) |

So "move validation to the API" is **not** a rewrite. The API is already
the authority (AGENTS.md non-negotiables). What is missing is the part of
validation a *client* consumes.

### 1.2 What is missing: the gaps a mobile developer would hit

**F1 — Most screens throw away the server's field messages.** Only five
files read `issues`: the guest booking form, the legal-agreement checkbox and
two admin filter pages. Every other form shows a toast with the top-level
`error`, which for a 400 is the words "Validation failed". A mobile developer
can do better than that. But nothing in the web app shows them how, and
nothing tests that `path` values match the fields the client sends.

**F2 — The web's own rules have drifted from the server's.** The forms that
validate locally (`PetForm.tsx` and `SignupPage.tsx` with zod, `guestDetails.ts`
by hand) disagree with the validators:

| Field | Web says | API says |
|---|---|---|
| Pet breed | required | may be empty |
| Pet photo | required | may be empty |
| Pet weight | > 0, decimals allowed (`step="0.1"`), no upper limit | whole pounds, 0–400 |
| Pet date of birth | required | in the past **and** within 50 years |
| Pet name, vet name/phone, notes | no length limit | 80 / 120 / 40 / 4000 characters |
| Guest allergies | no count limit | at most 20 |
| Error wording | "Add a breed (or “Mixed”)." | "Give your pet a name" (no full stop); styles vary per validator |

A mobile app built against the API would accept a pet with no breed, but the
website would refuse it. **Decided 2026-12-08: the web's rules win**, and the
API enforces them (V2).

**F3 — One drift is a live bug** (found by reading the code, not reproduced in
the running app yet). The pet form accepts a weight of `12.5` or `450`. The API
binds `weightLbs` as an `int`. So `12.5` fails JSON binding and gets the
generic `"Invalid JSON body"` with **no `issues` at all**, and `450` fails the
range rule. In both cases `PetForm.tsx:133` catches the error and shows
"Couldn’t save. Please try again." The person is never told which field is
wrong. Retrying cannot work.

**F4 — Business rules are copied into `web/src/lib`.** Each of these has a
server twin, and each is something a mobile app would have to copy again:

| Web file | What it decides | Server twin | Note |
|---|---|---|---|
| `lib/booking-priority.ts` | Lead time: 2 h for members, 24 h otherwise | `IEntitlementService` / `LeadTimeRefusal` | Hard-coded hours on the client |
| `lib/availability.ts` `stayProblem` | Drop-off and pick-up inside open hours | booking service | 160 lines of time maths |
| `lib/availability.ts` `hoursProblem` | Publishable hours: no overlap, at most 12 a day | `AvailabilityDayValidator` | |
| `lib/delivery.ts` | Which order statuses can be cancelled; fulfilment timings | `Services/Delivery.cs` | Comment says "keep the two in step" |
| `lib/pricing.ts` | Cart estimate: shipping, tax 8.25% | `StorePricing.cs` + `POST /orders/quote` | Estimate only, never charged |
| `lib/cancellation.ts` | Late-cancellation warning inside 12 h | **none** | Server doesn't know the rule. Mobile must copy it or skip it |
| `RescheduleDialog.tsx` | New time must be in the future | the service | |

**F5 — Which buttons appear is worked out from status on the client.** 86
status comparisons across 25 components decide things like "show Cancel",
"show Accept", "can this be rescheduled" (`VetDashboard.tsx:116`,
`BookingDetailPage.tsx:284-315`, …). Each one is a state-machine rule the
server already holds and the client re-derives.

**F6 — Errors are English sentences without codes.** `issues` carries
`{ path, message }` only. Of roughly 50 409s, a minority carry a `code`
(`account_exists`, `not_available`, `blocked`, `terms_required`, …). The
lead-time refusal, for example, carries numbers but no code. A mobile app that
wants to translate a message, or react to a particular refusal (open the
membership screen, jump back to a step), has to match on English text.

**F7 — A wrong type loses the field.** A body that fails JSON binding (a string
where a number goes, a decimal into an `int`) gets `"Invalid JSON body"` with no
path. That is fine for a broken client but useless for a form. F3 is this case.

**F8 — The OpenAPI document has no rules in it.** Swagger is on
(`Program.cs:112`), but FluentValidation rules aren't reflected in it. A
mobile developer generating models from it sees `name: string`, not
"required, at most 80".

---

## 2. The principle

> **The server decides; every client displays what the server decided.**

Concretely, the API becomes the single source for four things:

1. **Acceptance.** Already true.
2. **The message, and a code for it.** Every refusal names the field (`path`),
   says why in words a person can read (`message`), and carries a stable
   machine-readable `code` (plus any numbers in `params`). A client may show
   the message or translate the code. It never writes its own.
3. **What can be done now.** Resources that have a lifecycle say which actions
   the caller can take on them, so no client re-derives a state machine.
4. **The numbers behind the rules.** Limits (lengths, ranges, lead time, late
   cancel window, slots per day) are published by the API, so a client that
   wants an instant hint ("max 80 characters", a date picker that greys out
   tomorrow for non-members) reads them instead of hard-coding them.

What clients **keep**: instant, cosmetic hints such as `required`,
`type="email"`, `maxLength` read from the published limits, and the card
field, which Stripe validates itself. Those exist so the person isn't kept
waiting. They are never the authority, and a client that skips them loses
nothing but polish.

---

## 3. The work — six packages

Each is additive to the wire contract. The current web app keeps working after
every one, and V1 to V5 are API-side, so mobile can start against them while V6
moves the web over.

### V1 — Error contract with codes (API, 2–3 days)

- `issues[]` gains `code` and optional `params`:
  `{ "path": "pet.weightLbs", "code": "out_of_range", "message": "Weight must be between 0 and 400 lb", "params": { "min": 0, "max": 400 } }`.
  FluentValidation already has an error code per rule (`NotEmptyValidator`,
  `InclusiveBetweenValidator`, …). The filter maps them to a small, documented
  set (`required`, `too_long`, `too_short`, `out_of_range`, `invalid_format`,
  `invalid_choice`, `in_the_past`, …), and `.WithErrorCode(...)` covers the
  custom rules.
- **Every** 409 gets a `code`. `ApiResults.Conflict` takes it as a required
  argument, so a new refusal can't be written without one. The existing ~50
  call sites get codes (`lead_time`, `not_in_open_hours`, `not_cancellable`,
  `illegal_transition`, …).
- **Binding failures name their field (F7).** The filter reads the JSON path
  from the `JsonException` in `ModelState` and answers
  `{ path: "weightLbs", code: "invalid_type", message: "Enter a whole number" }`
  instead of a bare "Invalid JSON body".
- One message style across all validators (full sentences, full stop or not,
  decided once).
- Validators for the three admin queries (§1.1), for completeness.
- `REQUIREMENTS.md` §2.1 and `ARCHITECTURE.md` §3 updated. The code list lives
  in one C# class and is published (V5).

### V2 — Settle the drift (API, 0.5 day) — **decided 2026-12-08**

**Decision (Q3): the web's rules are the rules; the API enforces them.** Each
web form's rule moves into the API validator for that form. The API keeps its
own limits where the web has none (lengths, the 50-year date of birth, at
most 20 allergies, 400 lb), because those protect the data and contradict
nothing the web asks for.

| Validator | Field | Today (API) | After V2 (from the web form) |
|---|---|---|---|
| `PetInputValidator` (add pet) | `breed` | may be empty | **required**: "Add a breed (or “Mixed”)." |
| | `photoUrl` | may be empty | **required**: "Pick a photo." |
| | `weightLbs` | whole, 0–400 | whole, **1–400** (the form's "greater than 0") |
| | `dob`, vet name, vet phone | required | unchanged: already match |
| `PetPatchValidator` (edit pet) | `breed`, `photoUrl` | may be empty | **not empty when sent**; omitted still means "unchanged" |
| | `weightLbs` | 0–400 | 1–400 when sent |
| `GuestPetValidator` (guest booking) | all | — | unchanged: the guest form already matches the API (breed optional, whole pounds 0–400, date of birth in the past) |
| `SignupRequestValidator` | all | — | unchanged: already match |

**Weight stays whole pounds.** The two web forms disagree: add-pet offers
decimals (`step="0.1"`), and the guest form asks for whole pounds. Whole pounds
wins, because the guest form, the `pets."weightLbs" integer` column and the
API already agree on it. The add-pet form's decimal step is the bug in F3 and
becomes `step="1"`. Decimals would instead need `db/changes/016_…sql`,
`petapp.sql`, a DTO type change and `verify.sh`, about a day more.

**What this does not touch:** existing pets. The rules apply when a pet is
created, or when an edit sends the field. A stored pet with an empty breed
stays as it is until its owner edits the breed.

Tests: a 400 naming `breed`, `photoUrl` and `weightLbs` for each new rule on
create and on patch; omitted fields on a patch still pass. Existing tests and
seed helpers that create a pet with an empty breed or photo get one.

### V3 — Allowed actions on resources (API, 3–4 days)

Bookings, appointments, orders, adoption applications and pets gain:

```jsonc
"actions": {
  "cancel":     { "allowed": true, "warning": { "code": "late_cancellation", "hours": 12 } },
  "reschedule": { "allowed": false, "reason": { "code": "not_reschedulable" } },
  "accept":     { "allowed": false },
  "review":     { "allowed": true }
}
```

Computed per caller by the same lifecycle code that refuses the write. Two
paths cannot disagree, because there is only one. This replaces F5 and
`lib/delivery.ts`. It also brings the **late-cancellation warning onto the
server**, the one rule (F4) that currently lives only in the browser. Tests:
for every status and every role, `actions.X.allowed` must equal "the write
succeeds". Write that as one table-driven test per resource.

### V4 — Check without saving (API, 1–2 days)

Multi-step flows (guest booking, vet appointment, signup, add-pet wizard on a
phone) want to validate step 1 before step 3 exists. Two pieces:

- A request header `X-Leash-Validate-Only: true`, honoured by the validation
  filter on any write: it runs the validator and answers `204` or the same 400.
  No action body runs. That covers shape rules everywhere at once.
- For the rules that need the database (open hours, lead time), one read per
  flow that already half-exists: `GET /caretakers/{id}/availability` and the
  `earliestAt` the lead-time refusal already computes, exposed as a read, e.g.
  `GET /bookings/window?caretakerId=…` → `{ earliestAt, openHours }`. This
  replaces `stayProblem` and `booking-priority.ts`.

`POST /orders/quote` already does this for money and stays as it is.

### V5 — Publish the rules (API, 1–2 days)

- **OpenAPI carries the constraints.** Add the FluentValidation→OpenAPI bridge
  (`MicroElements.OpenApi.FluentValidation` or equivalent for the .NET 10
  OpenAPI stack), so lengths, ranges, patterns and required fields appear in
  the schema. Mobile generates its models and gets `maxLength: 80` for free.
- **`GET /config` gains a `rules` block** for the business numbers that are not
  field constraints: lead-time hours (member/standard), late-cancel hours,
  slots per day, planning horizon in months, the issue and conflict code
  lists. One place, read once at app start.

### V6 — Move the web app over (web, 3–5 days)

- One shared helper, `applyServerIssues(error, setError, fieldMap?)`. Every
  react-hook-form form calls it in its `catch`, so server messages land under
  the field. Hand-rolled forms use the same mapping. Every form in the app
  shows field errors, which fixes F1 and F3.
- zod schemas shrink to required-field hints whose limits come from
  `/config`. `guestProblems` likewise.
- Delete what V3/V4 replaced: `lib/delivery.ts` (cancel rule),
  `lib/cancellation.ts`, `lib/booking-priority.ts`, `stayProblem`, and the
  status-to-button logic in the 25 components (they read `actions`). Keep
  `lib/pricing.ts` only if the instant cart estimate is still wanted.
  Otherwise call `/orders/quote` on change.
- Walk every form at 1280 and 390 px with deliberately bad input and confirm
  that each message appears on its field.

### Tests (inside each package, not after)

- Per validator: a bad value for every rule gives the expected `path` **and**
  `code` (extends the existing endpoint tests).
- Contract test: every `path` the API can emit for a request type names a JSON
  property of that type, so a renamed DTO property can't silently orphan its
  field message.
- Contract test: no 409 without `code` (reflection over the call sites, or a
  middleware assertion in the test host).
- V3's table tests: `allowed` ⇔ write succeeds.

---

## 4. Order and effort

| # | Package | Side | Days | Unblocks mobile? |
|---|---|---|---:|---|
| V1 | Codes on every issue and conflict; binding errors with paths | API | 2–3 | **Yes**: the biggest single win |
| V2 | Settle the drift (decided: follow the web) | API | 0.5 | Yes |
| V5 | Rules in OpenAPI and `/config` | API | 1–2 | Yes |
| V3 | `actions` on lifecycle resources | API | 3–4 | Yes |
| V4 | Validate-only + booking window read | API | 1–2 | Yes, for multi-step flows |
| V6 | Web uses all of the above, mirrors deleted | Web | 3–5 | No; it makes web and mobile identical |
| | **Total** | | **~12–17** | |

V1 → V2 → V5 is the minimum a mobile developer needs (about 4–6 days). V3 and V4
remove the remaining re-implementation. V6 can trail mobile development.

---

## 5. Risks

| Risk | Mitigation |
|---|---|
| A web form regresses when its local rules are removed | V6 is done form by form, each walked with bad input; the server rules are already tested |
| More round trips on a slow mobile connection | Instant hints stay on the client (from published limits); validate-only is one small request per step, not per keystroke |
| `actions` disagrees with what the write does | Both come from one lifecycle method; the table test pins it |
| Message text changes break someone matching on English | V1 gives codes precisely so nobody has to; web is moved to codes in V6 |
| Old mobile builds can't be force-updated | All changes are additive under `/api/v1/`; nothing is removed or renamed |
| Scope creep into localisation | Codes make it *possible*; translating is a separate decision (Q2) |

---

## 6. Decisions needed

1. **Q1 — What is the mobile app built with?** BUILD_PLAN §8a assumed React
   Native sharing `web/src/types`, `api` and `lib`. If it is native (Swift /
   Kotlin) or Flutter, nothing in `web/src/lib` can be shared. That makes V3–V5
   necessary rather than nice to have, and it is presumably why the client is
   asking.
2. **Q2 — Will the apps be translated?** If yes, the codes in V1 are what the
   apps translate from, and messages become a fallback. If no, codes are still
   wanted for branching, and messages stay authoritative.
3. **Q3 — The F2 rows. Decided 2026-12-08: follow the web.** Breed and photo
   required when adding a pet, weight whole pounds 1–400, and the API keeps
   its length and date limits. Details and the one judgement call (whole
   pounds, where the two web forms disagreed) are in V2.
4. **Q4 — Is the late-cancellation warning a rule or a hint?** Recommended:
   keep it a warning (cancelling stays free, per C14), but have the server
   say when it applies (V3), so every app shows it the same way.

---

## 7. Phase 1 — what landed (2026-12-08, branch `api-validation`)

The three phases are **1: unblock mobile** (V1, V2, V5), **2: no copied rules**
(V3, V4) and **3: web switch-over** (V6).

**V1: codes on the error contract.**

- Each issue is `{ path, message, code, params? }`. `Http/ValidationIssues.cs`
  maps FluentValidation's built-in rules by themselves, and the customer-facing
  `Must(...)` rules carry `.WithErrorCode(...)` (and `.WithState(...)` for
  count limits). The codes are `IssueCodes` in `Leash.Core/Validation/ErrorCodes.cs`.
- Every 409 has a `code`. `ApiResults.Conflict(ConflictCode, message, extra)`
  takes one from a closed set of 40, so it can't be left out. The eight codes
  the web already read keep their names.
- A JSON value of the wrong type names its field (`invalid_type`, "Enter a
  whole number"). A body that isn't JSON is still "Invalid JSON body".
- Rules without a message of their own get plain-English defaults with no C#
  names, pinned to English (`Validation/DefaultMessages.cs`).

**V2: the pet rules follow the web**, as decided. Breed and photo are
required, weight is 1–400 whole pounds, on create and on any edit that sends
the field. The add-pet form now asks for whole pounds too. Two existing bugs
in the edit validator were fixed along the way: a too-long name said "Give
your pet a name", and weight and date-of-birth errors had the path
`weightLbs.value`.

**V5: the rules are published.**

- `GET /config` has `rules`: lead time (24 / 2 h), the late-cancel window (12
  h, now a server constant), slots per day (12), days per save (400), and both
  code lists.
- The OpenAPI document carries every validator's required fields, lengths,
  ranges and patterns (`MicroElements.Swashbuckle.FluentValidation` 7.3.3).

**Left for later, on purpose:**

- The ~20 non-validation 400s (`ApiResults.BadRequest("…")`, for example "That's
  your own listing") have no code. V1 scoped codes to issues and 409s.
- Some staff-only `Must` rules answer `invalid`: date-range filters, reason
  lengths, slot overlap. Their messages say what's wrong.
- Custom messages still mix "ends with a full stop" and "doesn't". Only the
  defaults were made consistent.
- The three admin queries (`StatsQuery`, `StaffAccessQuery`,
  `AdminPrivacyQuery`) still have no validator; their services clamp.
- A wrong type in a query string (`?limit=abc`) isn't mapped to a field.
- The web is unchanged apart from the pet form's weight field and the types
  (`ApiIssue`, `PublicRules`). Showing server issues on every form is V6.

---

## 8. Phase 2 — what landed (2026-12-09, branch `api-validation`)

**V3: `actions` on lifecycle records.** Bookings, vet appointments, orders,
adoption applications and pets now say what the caller may do next:

```jsonc
"actions": {
  "accept": { "allowed": false, "reason": { "code": "not_permitted" } },
  "cancel": { "allowed": true, "warning": { "code": "late_cancellation", "hours": 12 } },
  "review": { "allowed": false, "reason": { "code": "not_completed" } }
}
```

| Record | Actions | Where |
|---|---|---|
| Booking | accept, decline, start, complete, cancel, review | the participants' reads (one, lists, schedules) and every write's answer |
| Vet appointment | confirm, decline, start, complete, cancel, reschedule, review | the same |
| Order | cancel, pay | the customer's reads and writes; not store operations |
| Adoption application | review, approve, reject, withdraw, pay, complete | the applicant's and the shelter's reads and writes |
| Pet | delete | the owner's reads and writes; not a caretaker or vet reading it |

- **One rule, two callers.** Each service's status-move check
  (`CheckMove`, plus `CheckReschedule` for appointments) is now one method
  that the write calls and that `ActionsFor` calls. A button and the write
  can't disagree about the record's own state.
- **`reason.code`** is the 409 code the write would answer with, or
  `not_permitted` when the write would be a 403 (the other side's move).
  **`warning`** is the late-cancellation warning: cancelling inside 12 hours,
  or after the start, stays allowed and free (C14; Q4 built as recommended, not yet confirmed).
- A move to the status the record already has is a harmless no-op for the
  write but reads as not allowed: it's nothing to offer as a button.
- **What `actions` doesn't model**, on purpose: rules about *other* records —
  a rival application already approved, the listing taken, the animal still
  booked when completing an adoption — and races. The write stays the
  authority and refuses those with its usual 409 code.
- `order.actions.pay` means "there's a payment to finish" (pending payment).
  The retry endpoint also answers for a settled order, but there's nothing to
  offer then.
- Cost: a page of bookings or appointments finds "already reviewed" with one
  extra query (`IReviewRepository.ListReviewedSubjectsAsync`). A pet costs one
  history count; an approved application with a fee, one payment read.
- `/config`'s `rules.actionCodes` lists the two non-conflict codes
  (`not_permitted`, `late_cancellation`).

**V4: check without saving.** Any write sent with `X-Leash-Validate-Only: true`
saves nothing:

- **Every write** checks its body's shape: `204`, or the same `400` with the
  same issues. The validation filter answers before the action runs, so no
  rate limit is spent and no row is touched. A `204` here says nothing about
  the database rules.
- **`POST /bookings` and `POST /appointments`** also run every database rule:
  the create runs in a transaction that is never committed, so the answer is
  the write's own (`lead_time` with `earliestAt`, `not_available`,
  `service_not_offered`, `mode_not_offered`, …) or `204`.
- **`POST /guest/bookings` and `POST /guest/appointments`** run the booking's
  rules (dates, standard lead time, provider, service or species and mode,
  open hours), never the account or the agreement. Checking the account would
  tell anyone whether an email is registered. The agreement is the last step
  of a form, so checking it would block every earlier step. Both stay the
  write's. No guest throttle is spent.
- The provider rules were moved into one method per service
  (`ProviderRulesAsync`) that the write and the guest check share.

**What V4 replaces, and what it doesn't.** The planned
`GET /bookings/window` read wasn't built. The check covers what it was for:
it answers lead time with `earliestAt`, and open hours with `not_available`,
from the same code the write runs. `/config` already has the lead-time hours,
and `GET /caretakers/{id}/availability` already lists the published hours for
drawing a picker. So `stayProblem` and `booking-priority.ts` can go in V6.

**Checked by:**

- **The tables** in `ActionsContractTests`. For every status and both sides,
  each action's `allowed` equals "the write succeeds and changes something",
  and each refusal's code is the write's. This covers bookings, appointments
  (including reschedule), orders (every status) and applications.
- Reviews both ways and once; the late warning at 11 h but not 13 h, on both
  sides, after the start, never on a finished booking.
- The fee before and after paying, and completing an adoption only once it's
  paid.
- A pet's delete; store operations reading an order without buttons.
- The JSON shape.
- Validate-only on a pet, a booking, an appointment and a guest booking,
  confirming each saves nothing.

**Left for V6 (phase 3, the web):** the web still decides its buttons from
`status`, and still has `lib/cancellation.ts`, `lib/delivery.ts`
(`canCustomerCancel`), `lib/booking-priority.ts` and `stayProblem`. The types
for `actions` and `actionCodes` are in `web/src/types`; nothing reads them yet.

## 9. Phase 3 — what landed (2026-12-09, branch `api-validation`)

**V6: the web reads the server instead of copying it.** Every rule now has one
home, the API; the web shows what the API says, where the person can fix it.

**Server messages on the field.** `web/src/lib/serverErrors.ts` has the helpers:

- `applyServerIssues` for react-hook-form forms;
- `serverProblems` for hand-rolled forms;
- `errorMessage` for a toast;
- `refusalCode` for branching on a 409.

An issue's `path` finds its field by exact name, then through the form's
map (`vetContact.phone` → `vetPhone`, `shippingAddress.postalCode` →
`postalCode`, `pricing[2]` → that service's price), then by its parent.
Whatever finds no field goes to a toast. Every form that saves shows field
errors (F1, F3):

- the pet, signup and guest forms;
- booking and appointment requests;
- the caretaker, vet and shelter profiles;
- the visit summary, the adoption application, change email, checkout;
- set and reset password, and reviews.

The admin forms only got `errorMessage`: their inputs are filters and reasons
with little to get wrong.

**Each step asks the server before moving on.** These steps send their next
step's body with `X-Leash-Validate-Only` (V4) and show the answer on the same
step:

- the booking and appointment requests, signed-in and guest;
- checkout's address;
- a caretaker's or vet's hours, debounced while they type.

`web/src/lib/requestProblems.ts` puts a booking refusal where it belongs:

- `lead_time` and `not_available` go under the date or time, with the
  earliest allowed time. A non-member also gets a link to Leash Plus.
- `service_not_offered`, `mode_not_offered` and `species_not_accepted`
  go on their field.

**Buttons read `actions`** (`web/src/lib/actions.ts`). This covers the booking
and appointment pages, the caretaker, vet and shelter dashboards, orders,
adoption applications, and removing a pet. A late cancel asks first only when
the server sends `warning.late_cancellation`, using the server's hours.

Two behaviour changes came out of this, both now matching the server:

- the shelter dashboard offered Approve on a *submitted* application, which
  the server only allows once it is under review;
- it didn't offer Decline on an approved one, which the server allows.

**Deleted copies:**

- `lib/cancellation.ts` and `lib/booking-priority.ts`;
- `canCustomerCancel` from `lib/delivery.ts`, which keeps only the delivery
  timeline copy for the help page;
- `stayProblem`, `hoursProblem` and `MAX_SLOTS_PER_DAY` from
  `lib/availability.ts`;
- the guest species rule;
- the reschedule "must be in the future" check;
- the password length checks;
- the email and phone patterns in `guestProblems`.

The zod schemas and `guestProblems` now only check that required fields are
filled. Limits shown in the UI (slots per day, lead times on the Plus page)
come from `/config` through `usePublicRules`. `lib/pricing.ts` stays: it is an
instant estimate, and the order's total is the server's.

**Two API fixes the walk found:**

- **Email.** FluentValidation's `EmailAddress()` accepts `sam@nowhere`. The
  web used to catch that itself, so once it stopped, the address got through.
  `EmailRule.ValidEmail()` (text, `@`, a domain with a dot, no spaces, judged
  trimmed) now backs every email field: signup, forgot password, guest
  contact, change email and the privacy request. It answers
  `invalid_format` / "Enter a valid email.". No stored account fails it.
- **Allergies.** A blank allergy and a too-long allergy shared one message
  ("cannot be blank"). Each now says what is wrong.

**Walked** in headless Edge at 1280 and 390 px against a scratch database,
with bad input. Each message showed on its field, or under the time:

- the pet form: 12.5 lb, 450 lb, a birthday in 2999;
- Dr Ruiz's editor: overlapping hours. "Open day" stays disabled until the
  hours pass.
- Maya booking tomorrow 09:00: 24 hours' notice, the earliest time, and the
  Plus link.
- a guest with a bad email and phone;
- signup: a short password, and a taken email;
- checkout: a ZIP over 20 characters;
- the shelter's buttons;
- Cancel shown on a fresh order and hidden on a delivered one;
- the late-cancel prompt on a booking.

**Still open:**

- The visit-summary section still decides whether to show from the
  appointment's status, because it is a records read, not a lifecycle move.
- The API's postal code only needs to be filled. The reference asks for at
  least 3 characters. That gap predates this work.
