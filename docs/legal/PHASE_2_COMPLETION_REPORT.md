# GDPR Phase 2 — completion report

**Phase:** notices, acceptances and consents (`GDPR_PLAN.md` Phase 2).
**Completed:** 2026-12-05, on the `gdpr` branch.
**For:** the client, the reviewing lawyer, and the next developer.

> Phase 2 is technically complete. **That does not certify GDPR compliance.** Every legal document is
> a draft marked **DRAFT — PENDING LEGAL REVIEW**. Until a qualified lawyer reviews and approves the
> documents and the open decisions, they remain launch blockers (section 10).

---

## 1. What was already in place

Before this phase the app had no legal documents, no record of what anyone accepted, and no age check.
That gap was recorded as G7 and G14 in `GDPR_PLAN.md`.

Earlier phases had already built these, and Phase 2 extends them rather than duplicating them:

- **The personal data map.** `PersonalDataMap`, `Purposes` and `Decisions`, with tests that fail if a
  column has no rule. Marketing email (P17) and optional cookies (P18) were already listed as
  consent-based purposes, marked "not active".
- **The inventory of cookies and browser storage.** It is in the map and in `docs/personal-data.md`.
  The cookie policy is built from it.
- **The erasure plan and the export plan** (Phases 3 and 4). The new tables plug into both.
- **The staff role model and the admin audit log.** Publishing uses the existing `admin` and `privacy`
  roles and `IAuditLog`.
- **The activity log**, including a test that every endpoint that changes data is covered.
- **Signup, Google sign-in and guest booking.** These existing flows were extended, not replaced.

## 2. What was newly built

- **Versioned legal documents.** The terms of service, the privacy notice and the cookie policy, each
  with a version number, language, Markdown text, status and effective date.
  - A version is a **draft** until it is published. **Scheduled**, **current** and **superseded** are
    worked out from the dates, not stored.
  - Each version also has:
    - a **legal review** status (pending or approved; approved needs a reference to the approval);
    - a **material** flag (whether people must answer again);
    - a change summary;
    - the names of the person who drafted it and the person who published it.
  - Only published versions are ever shown to the public or offered for acceptance.
  - A published version **cannot be changed or deleted**. The API refuses, and a database trigger
    refuses as well.
- **Acceptance and acknowledgement records.** Each record holds the person, the document, the exact
  version, the time (UTC) and the source.
  - Sources: signup, Google sign-up, guest booking, the update prompt, and Your data.
  - A terms acceptance also holds the age the person confirmed.
  - **No IP address** is stored.
  - Each person has one record per version, so a repeated acceptance writes nothing.
  - Acknowledging the privacy notice is kept separate from consent.
- **The agreement at the door.** Signup, Google sign-up and both kinds of guest booking (caretaker and
  vet) send three things: the terms version the form showed, the notice version it showed, and an age
  box. The server checks them and records them in the same transaction as the account or booking.
  - If any of the three is missing, nothing is created or stored.
  - If a document changed while the form was open, the answer is 409 `documents_changed`.
  - A guest's acceptance is recorded on their guest record, without forcing them to create an account.
  - A new Google account is not created without the agreement.
- **Re-acceptance.**
  - A material new version of the terms is asked of each signed-in person once. Until they accept it,
    they cannot start anything new: a booking, an appointment, an order, a membership or an adoption
    application. The API answers 409 `terms_required`.
  - Reading, cancelling, messaging and every privacy right keep working.
  - A material new privacy notice is shown once and acknowledged. It does not block anything.
  - A correction (not material) is not asked again, but it must say what changed.
  - An answered version is never shown again, and every earlier record is kept.
- **The age policy.**
  - The minimum age is configurable (`Legal:MinimumAge`, default 18) and cannot be set below 13.
  - It can also be set per country (`Legal:MinimumAgeByCountry:{CC}`), ready for when the app knows a
    person's country.
  - What an underage visitor sees: an unticked age box stops signup or booking with the message "Leash
    is for people aged 18 or over. Please confirm your age to continue." Nothing is stored. What else
    to tell them is a client and lawyer decision (section 8).
- **Consents.** Marketing email and optional cookies each have a consent record. Each record holds the
  purpose, the notice version in effect, the time and source it was given, and the time and source it
  was withdrawn.
  - Both purposes are **disabled and not offered** (`Legal:Consents:*` set to false).
  - Granting a purpose that is not offered is refused. Withdrawing always works.
  - Consent is never bundled with the terms.
- **The admin console.** **Legal** is a new section of the admin console.
  - It lists every version with its status and review status.
  - It shows how many active accounts still owe the current terms or notice, and who they are.
  - It shows the settings.
  - Admins can draft blank or from the repository text, edit with a preview, delete drafts, and
    publish.
  - Publishing needs an explicit choice between pending review and approved. There is no default.
    Approved needs a reference to the approval. The publisher must also tick that the version cannot
    be changed.
  - Privacy staff can read; only admins can draft and publish. Every change is audited (`legal.draft`,
    `legal.publish`).
  - The admin user page shows a person's acceptances, acknowledgements and consents.
- **Privacy rights stay consistent.** Erasing an account deletes its three kinds of record (D18). The
  copy of a person's data includes them. Retention follows the account (P19). `docs/personal-data.md`
  was regenerated.

## 3. Database changes

**`db/changes/013_legal.sql`.** `db/petapp.sql` was updated in the same commit, and `db/verify.sh`
prints ✓ IDENTICAL.

| Table | What it holds |
|---|---|
| `legal_documents` | The document's kind, language, version, title, text, status and legal review; the approval reference; the material flag; the change summary; the effective date; who created and published it, and when. Unique per kind, language and version. Trigger `legal_documents_frozen`: no UPDATE or DELETE of a published row |
| `terms_acceptances` | The person, the document, the version, when it was accepted, the source and the age confirmed. Unique per person and document |
| `notice_acknowledgements` | The person, the document, the version, when it was shown and acknowledged, and the source. Unique per person and document |
| `consents` | The person and the purpose; the notice version; when and from where it was granted; when and from where it was withdrawn. At most one open consent per purpose |

**`db/devseed/D002_legal_documents.sql`** is for development and tests only. It is generated by
`db/devseed/legal-seed.mjs` from `docs/legal/`. It publishes version 1 of each document as pending
review, and records an acceptance for every seeded account.

**Applying it:** applied to `petapp_dev`. Apply it to `leash_review` after `012`. The steps are in
`deploy/README.md`.

## 4. API changes

**Public:**
- `GET /api/v1/legal/current`
- `GET /api/v1/legal/{kind}?version=`
- `GET /api/v1/legal/{kind}/versions`

**For the signed-in person:**
- `GET /api/v1/me/legal` and `POST /api/v1/me/legal` (the update prompt)
- `GET /api/v1/me/consents`
- `PUT /api/v1/me/consents/{purpose}`

**Admin:**
- `GET /api/v1/admin/legal`
- `GET /api/v1/admin/legal/templates/{kind}`
- `GET /api/v1/admin/legal/outstanding`
- `GET /api/v1/admin/legal/{id}`
- `POST /api/v1/admin/legal`
- `PATCH /api/v1/admin/legal/{id}`
- `DELETE /api/v1/admin/legal/{id}`
- `POST /api/v1/admin/legal/{id}/publish`
- `GET /api/v1/admin/users/{id}/legal`

**Changed:**
- `POST /auth/signup`, `POST /guest/bookings` and `POST /guest/appointments` take an `agreement` field.
- `GET /auth/google` takes `terms`, `notice` and `age`. A new account without them is redirected to
  `/signup?error=GoogleAgreement`, or to `DocumentsChanged`.
- `[RequiresCurrentTerms]` is on `POST /bookings`, `/appointments`, `/orders`, `/membership/checkout`
  and `/adoptions/applications`.

**Configuration (`Legal:*`):**
- `MinimumAge`
- `MinimumAgeByCountry:{CC}`
- `Language`
- `Consents:MarketingEmail`
- `Consents:OptionalCookies`

## 5. Frontend changes

- **Public pages.** `/legal/terms`, `/legal/privacy` and `/legal/cookies`. Each lists every published
  version and shows the pending-review banner. The footer links to all three.
- **The agreement.** The terms and age boxes, with a link to the privacy notice, on:
  - signup, used for both email and Google signup;
  - the caretaker guest booking;
  - the vet guest booking.

  A changed document reloads with an explanation.
- **The update prompt** (`LegalUpdatePrompt`). It opens when something is owed, and again whenever the
  API answers `terms_required`.
- **Your data.** It now has optional uses of your data (consent switches with their history) and which
  versions of the terms and notice you accepted.
- **Admin.** The **Legal** tab (the overview, who still owes, the settings), the document editor and
  publish form, and a "Terms and consents" panel on the user page.
- **Markdown.** A small renderer with no new package and no HTML. Links are limited to http(s), mailto
  and this site.
- **The support page.** Its answers about privacy and deleting an account were corrected; they
  predated Phases 3 and 4.

## 6. Legal drafts created

All are in `docs/legal/`. All are marked DRAFT — PENDING LEGAL REVIEW, and use `[placeholders]`,
`[CLIENT DECISION REQUIRED]` and `[LAWYER]` where information is missing.

| File | Notes |
|---|---|
| `privacy-notice.md` | Built from `docs/personal-data.md`: the controller, the data, the purposes and provisional bases, the recipients (Stripe, Resend, Google, the host), transfers, retention (Phase 5), rights, mandatory and optional data, no automated decisions, age |
| `terms-of-service.md` | Built from the app's actual rules. Every commercial gap is marked |
| `cookie-policy.md` | The real cookies and storage (`leash.session`, `leash.oauth`, `.AspNetCore.Correlation.*`, `leash-cart`) and Stripe.js on the card step. No analytics or tracking found |
| `caretaker-agreement.md` | The working assumption is an independent controller. The alternatives are flagged |
| `vet-agreement.md` | Leash controls the record kept in Leash (client's choice of 2026-12-03). Processor (Art. 28) and joint-controller (Art. 26) models are flagged for the lawyer |
| `shelter-agreement.md` | Independent controller of its own decisions. Processor if shelters use Leash as their own tool |
| `lawyer-review-checklist.md` | The 12 questions, each with the current assumption, the technical evidence and the decision required |

## 7. Tests run and results

| Check | Result |
|---|---|
| `cd API && dotnet test`, the full suite | **1526 passed, 0 failed** (21 min). Before Phase 2: 1490. The 36 new tests are `LegalEndpointTests` and `LegalServiceTests` |
| `cd web && npm run build` | Built |
| `cd web && npx oxlint src --deny-warnings` | 0 warnings |
| `./db/verify.sh` | ✓ IDENTICAL |
| Browser walk (headless Edge, development) | 27 of 27 checks passed (below) |

The new tests cover each item the brief listed:

| Brief item | Test |
|---|---|
| Version creation | publishing assigns v2 |
| Draft versus published visibility | `Anyone_sees_the_published_versions_…_never_a_draft` |
| Publication authorization | `Only_an_admin_drafts_or_publishes…`; anonymous 401 on every route |
| Acceptance recording | `Signup_records_the_exact_versions…` |
| Duplicate handling | repeating an acceptance writes nothing; granting a consent twice still gives one |
| Guest acceptance | `A_guest_accepts_on_their_guest_record…` |
| Google flow | `A_new_Google_account_needs_the_agreement…` |
| Re-acceptance | `New_terms_hold_new_bookings…`; corrections; scheduled versions; age confirmation |
| Notice acknowledgement | `A_new_privacy_notice_is_acknowledged_not_accepted…` |
| Marketing opt-in and withdrawal | `Marketing_is_off_and_not_offered_by_default…`; `Marketing_consent_is_given_explicitly_withdrawn…` |
| History kept | both versions remain in every re-acceptance test |
| Immutability | `A_published_version_cannot_be_changed_or_deleted_by_anyone`, by the API and by the database |
| Age configuration | `The_minimum_age_is_configurable_per_country…`; `The_configured_age_is_what_signup_asks_for…` |
| Admin authorization | customers, ops staff, and support-and-finance staff are each refused every admin action |

Existing tests were not weakened. Tests that create accounts now send an agreement, as a real client
must.

**The browser walk:**

1. The public pages show the pending-review banner.
2. A guest booking is refused without the age box, then created with it; the acceptance is on the
   guest record.
3. The signup form refuses unticked boxes and creates nothing; ticked, it records the terms, the notice
   and the age, and no consent.
4. An admin publishes version 2 through the editor. The publication is audited, and the published
   version cannot be edited.
5. The update prompt appears with the change summary. A booking is held with `terms_required`, while
   the privacy page still works. After accepting, both acceptances are kept and the person is not
   asked again.
6. Marketing email is turned on and then off under Your data; the withdrawal is recorded.

The walk's data was removed from `petapp_dev` afterwards.

## 8. Decisions the client still has to make

- The company's legal name, address, registration number and privacy and support contacts.
- The launch countries and languages.
- What to tell a person under the minimum age.
- The commercial rules:
  - cancellation windows and fees for care and vet bookings;
  - who the seller of record is;
  - payouts and the platform fee;
  - Leash Plus billing, refunds and price changes;
  - whether the adoption fee is refunded when an animal is returned;
  - whether off-platform contact is restricted.
- For providers:
  - what background check is run on caretakers, and by whom (U4);
  - insurance requirements;
  - how vet licences are checked.
- The hosting provider, region and backups (U1), and Resend's region (U2).
- Whether marketing email stays off (D13). It is off today.
- When to publish the documents: first as pending review, and again once approved.

## 9. Decisions the lawyer still has to make

These are the 12 questions in `lawyer-review-checklist.md`:

1. Controller identity and DPO, and the roles for vets and shelters.
2. The privacy notice's accuracy and its legal bases, including the legitimate-interest assessments and
   Art. 10.
3. International transfers and DPAs.
4. The cookie exemption, including Stripe's cookies.
5. The minimum age in each country.
6. The re-acceptance approach and notice periods.
7. Whether acceptance records without IP addresses are enough evidence, and D18 (how long the records
   are kept after deletion).
8. Whether acknowledgement is distinct from consent, and the wording.
9. Whether professional agreements are needed.
10. The enforceability of the terms, and liability.
11. Consumer law: withdrawal, cancellation, refunds and subscriptions.
12. Country-specific requirements.

## 10. Remaining launch blockers

1. **Lawyer approval of the documents.** The privacy notice, terms and cookie policy must be approved
   and then published as "approved" with a reference to the approval. Today they are published only as
   pending review, in development.
2. **The answers to sections 8 and 9.** In particular:
   - the company details;
   - the launch countries and the age per country;
   - the commercial rules in the terms;
   - the roles for vets and shelters;
   - the transfer mechanisms.
3. **The professional agreements.** If the lawyer says they are needed, each becomes a new document
   kind accepted when a person takes the role. That is further development.
4. **The review server.** Apply `013_legal.sql` on `leash_review` and publish the first versions from
   Admin → Legal.
5. **The phases still to build.** Phase 6 (security, transfers, breach readiness) and Phase 7 (the walk
   and sign-off) are separate.
