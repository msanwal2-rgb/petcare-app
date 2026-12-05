> **DRAFT — PENDING LEGAL REVIEW.** Prepared by the development team for the reviewing lawyer. It states
> what the software does today and the assumptions it was built on. None of the assumptions is legal
> advice, and none has been approved.

# Lawyer review checklist — GDPR Phases 2 and 6

**For:** the lawyer reviewing Leash before launch, and the client who answers the business questions.
**Prepared:** 2026-12-05 (questions 1–12, Phase 2; 13–16, Phase 6).

Also for review (Phase 6): `docs/processors.md` (processors and transfers), `docs/breach-runbook.md`
(breach procedure, risk assessment and register templates, drill), `docs/staff-data-policy.md` (staff
rules), and `docs/dpia-screening.md`.

## How to use this

Each question below has three parts:

- **Current assumption.** What the software and the draft documents assume today.
- **Technical evidence.** Where that is visible: the code, the database, or the document. File paths are
  in the repository.
- **Decision required.** What the lawyer (or the client, where marked) has to decide. Until it is
  decided, the question is a launch blocker.

The documents under review:

| Document | File | In the app |
|---|---|---|
| Privacy notice | `docs/legal/privacy-notice.md` | Yes, published as version 1, marked pending review |
| Terms of service | `docs/legal/terms-of-service.md` | Yes, published as version 1, marked pending review |
| Cookie policy | `docs/legal/cookie-policy.md` | Yes, published as version 1, marked pending review |
| Caretaker agreement | `docs/legal/caretaker-agreement.md` | No |
| Vet agreement | `docs/legal/vet-agreement.md` | No |
| Shelter agreement | `docs/legal/shelter-agreement.md` | No |

Background for every question: `GDPR_PLAN.md` (the plan and its decisions) and `docs/personal-data.md`
(every column of personal data, its purpose, legal basis, retention and recipients, generated from the
code).

When a lawyer approves a document, an administrator publishes that exact text as a new version, with
"approved" and a reference to the approval (who and where it is recorded). The app then stops showing
"DRAFT — PENDING LEGAL REVIEW" on it. A version cannot be marked approved without that reference, and
a published version can never be changed.

---

## 1. Controller identity and DPO requirement

**Current assumption.** The operating company is the controller for the platform. Its name, address,
registration number and privacy contact are placeholders. No DPO is named; whether one is required is
open. Caretakers are independent controllers of what they receive for a booking. For vets, the client
chose on 2026-12-03 (pending the lawyer) that Leash controls the pet's health record kept in Leash and
the vet keeps their own clinical records. Shelters are independent controllers of their adoption
decisions. Stripe is both a processor and an independent controller. Google is an independent
controller.

**Technical evidence.**
- `GDPR_PLAN.md` Part B1 (roles table) and B3 ("Building on the recommended answers").
- `privacy-notice.md` §1 (placeholders), §6 (recipients).
- `vet-agreement.md` §5 and `shelter-agreement.md` §4 set out the alternative models.
- Vets can read and add to a pet's health record only while they have a live appointment
  (`MedicalRecordService`, `AccessService`).

**Decision required.**
- Lawyer: confirm each role, especially vets (model a, b or c in `vet-agreement.md` §5) and shelters.
- Lawyer: is a DPO required (Art. 37)? If yes, who, and where are their contact details published?
- Client: the company's legal name, registered address, registration number and privacy contact.
- Lawyer: the EU representative (Art. 27), if the company is not established in the EU.

## 2. Privacy notice accuracy and legal bases

**Current assumption.** The notice describes what the code does. Each legal basis is provisional:
- contract (Art. 6(1)(b)) for accounts, bookings, messages, orders and payments;
- legal obligation (6(1)(c)) for invoices and privacy requests;
- legitimate interests (6(1)(f)) for security, error monitoring, the activity log, reviews and internal
  analysis;
- consent (6(1)(a)) only for marketing email and optional cookies. Neither is offered.

**Technical evidence.**
- `docs/personal-data.md` §3 (purposes P1–P19 with their bases) and §5 (every column).
- `API/src/Leash.Core/Privacy/Purposes.cs` and `PersonalDataMap.cs`. A test fails if a column has no
  purpose.
- `privacy-notice.md` §§2–5.

**Decision required.**
- Lawyer: confirm or correct the basis for each purpose.
- Lawyer: write the legitimate-interest assessments for P8 (reviews), P11–P14 (security, errors,
  activity log, internal analysis).
- Lawyer: P7 (adoption applications): steps before a contract, or legitimate interests?
- Lawyer: P9 (provider verification). A caretaker "background check" may be criminal-record data
  (Art. 10). Today only a status is stored. What basis applies, and may it be collected at all?
- Lawyer: is the wording clear and plain enough (Art. 12)?

## 3. International data transfers and safeguards

**Current assumption.** The plan is to keep hosting, the database, backups and email in the EU/EEA
(D12). The production host is **not chosen** (U1). Stripe, Resend and Google may process data outside
the EEA under their own safeguards. Those safeguards are not confirmed.

**Technical evidence.**
- `docs/processors.md` — the processor and transfer register (Phase 6): what the code sends to each
  recipient, and what is still unknown for each (role, region, DPA, mechanism, TIA).
- `GDPR_PLAN.md` Part B5 and D12, D14.
- `privacy-notice.md` §4 and §5 (placeholders).
- Third parties in the code: Stripe (payments, Stripe.js on the card step), Resend (email), Google
  (optional sign-in). No analytics or advertising code. `ThirdPartyLeakTests` keeps it that way.

**Decision required.**
- Client: the hosting provider and region, the backup location, and Resend's region.
- Lawyer: the transfer mechanism for each processor outside the EEA (adequacy decision, the EU–US Data
  Privacy Framework, or standard contractual clauses), and whether each needs a transfer impact
  assessment.
- Lawyer: check that each processor's data processing agreement (Art. 28) is in place.

## 4. Cookie consent exemption

**Current assumption.** Every cookie and storage item is strictly necessary, so no consent banner is
shown:
- `leash.session`: the sign-in session. 30 days, HttpOnly.
- `leash.oauth`: Google sign-in in progress. 10 minutes.
- `.AspNetCore.Correlation.*`: protects the Google sign-in against forgery.
- `leash-cart`: the shopping cart, in localStorage.

Stripe.js loads only on the card-payment step. Stripe says the cookies it sets there are for fraud
prevention.

**Technical evidence.**
- `cookie-policy.md` (each item with its purpose, duration and why it is needed).
- `API/src/Leash.Api/Auth/` (cookie names and lifetimes).
- `web/src/store/cart.ts` (localStorage).
- `web/src/components/store/PaymentForm.tsx` (Stripe.js on the card step only).
- `WebSecurityPolicyTests` (the content security policy allows no other script source).
- Optional cookies are switched off (`Legal:Consents:OptionalCookies`, P18). A consent record for them
  exists but is never offered.

**Decision required.**
- Lawyer: confirm the strictly-necessary exemption (ePrivacy Art. 5(3) as implemented in each launch
  country) for each item.
- Lawyer: do Stripe's fraud-prevention cookies need consent, or a notice only?
- Lawyer: does the cart in localStorage need consent? The working view is no: the person asked for it.

## 5. Minimum age in each launch country

**Current assumption.** You must be **18** to create an account or book (D16), because accounts lead to
contracts and payments. The age is confirmed with a checkbox ("I am 18 or older"); no date of birth is
collected.

If the box is not ticked, nothing is created or stored. The person sees: "Leash is for people aged 18
or over. Please confirm your age to continue." What a person under 18 should do instead (for example,
ask a parent) is not decided.

The age can be configured overall (`Legal:MinimumAge`) and per country
(`Legal:MinimumAgeByCountry:{CC}`), and it can never be set below 13. The app does not yet know a
person's country, so the overall value is used.

GDPR Art. 8 sets the age of *digital consent* (13 to 16 by country) for consent-based services. It does
not set 18, and Leash does not rely on consent for its service.

**Technical evidence.**
- `API/src/Leash.Core/Legal/LegalPolicy.cs`.
- `LegalService.ValidateAgreementAsync` (refuses without the box).
- `terms_acceptances."confirmedMinimumAge"` (records the age the person confirmed).
- Tests: `LegalServiceTests.The_minimum_age_is_configurable_per_country_and_never_below_13` and
  `LegalEndpointTests.Signup_without_a_complete_agreement_creates_nothing`.
- `terms-of-service.md` §2.

**Decision required.**
- Client: the launch countries.
- Lawyer: for each country, the minimum age to hold an account and to make a contract, and whether a
  checkbox is enough or the age must be verified.
- Client and lawyer: what to tell a person who is under the minimum age.

## 6. Re-acceptance requirements for new document versions

**Current assumption.**
- **A material new version of the terms.** Each signed-in person is asked once to accept it. Until they
  do, they cannot start anything new (a booking, an appointment, an order, a membership, an adoption
  application); the API refuses with `terms_required`. Reading, cancelling, messaging about what
  already exists, and every privacy right keep working. What was agreed under the old terms carries on
  under them.
- **A new privacy notice.** It is shown once and acknowledged. It does not block anything.
- **A correction.** The publisher can mark a version as "not material" (with a summary of what
  changed). People are not asked again.
- **The cookie policy.** It is published and versioned, but no one is asked to accept it.

A version can be scheduled to take effect on a later date. An answered version is never shown again,
and every earlier acceptance is kept.

**Technical evidence.**
- `LegalService` ("required" = the newest material version in effect).
- `RequiresCurrentTermsAttribute` and the endpoints it is on.
- `legal_documents."materialChange"` and `"effectiveAt"`.
- `web/src/components/legal/LegalUpdatePrompt.tsx`.
- Tests: `LegalEndpointTests.New_terms_hold_new_bookings_until_accepted_and_both_acceptances_are_kept`,
  `A_correction_is_not_asked_again_but_must_say_what_changed` and
  `A_version_effective_later_is_scheduled_and_owed_by_nobody_yet`.

**Decision required.**
- Lawyer: is blocking new activity until the new terms are accepted lawful and proportionate in each
  country? Is advance notice required before new terms take effect (for example, 30 days), and to
  business users under the Platform-to-Business Regulation (15 days)?
- Lawyer: which kinds of change count as material?
- Lawyer: is acknowledging a new privacy notice enough, or is informing people without blocking (by
  email or a banner) the better practice?
- Lawyer: what should happen to a person who will not accept the new terms? Today they keep their
  account and their rights, and can delete it.

## 7. Whether acceptance records without IP addresses are sufficient evidence

**Current assumption.** No IP address or device data is stored with an acceptance. That data is not
needed to prove the record, and collecting it would go against data minimisation.

Each record holds:
- who;
- which document and the exact version (its full text is kept, unchangeable);
- when (UTC);
- the source: signup, Google signup, guest booking, update prompt, or Your data;
- for the terms, the age the person confirmed.

**Technical evidence.**
- `db/changes/013_legal.sql`: the tables `terms_acceptances`, `notice_acknowledgements` and `consents`.
  None has an IP column. A test checks this.
- A published version is frozen by a database trigger. A test checks this.
- The general activity log also records "accepted the terms" (`user.terms_accepted`).

**Decision required.**
- Lawyer: is this sufficient evidence of acceptance, and of consent when consent is used (Art. 7(1))?
- Lawyer: how long should the records be kept after an account is deleted (D18)? Today they are deleted
  with the account. The alternative is to keep a minimal record for the limitation period of claims.

## 8. Whether privacy notice acknowledgement is distinct from consent

**Current assumption.** Yes:
- Showing the notice is information (Art. 13). It is recorded as "shown and acknowledged", never as
  consent.
- Signing up is not consent to anything optional.
- Consent is a separate record, per purpose, off by default, given only by the person switching it on
  under Your data, and withdrawn the same way.
- Marketing email is not offered (D13). Nothing sends it.

**Technical evidence.**
- Separate tables (`notice_acknowledgements` and `consents`).
- `LegalPolicy.Purposes`: both consents are switched off.
- `LegalService.SetConsentAsync` refuses to grant a consent that is not offered. Withdrawing always
  works.
- Tests: `LegalEndpointTests.Signup_records_the_exact_versions_...` (no consent rows),
  `Marketing_is_off_and_not_offered_by_default_and_withdrawing_always_works` and
  `LegalServiceTests.Marketing_consent_is_given_explicitly_withdrawn_and_its_history_kept`.
- The signup form text: "Reading it is not agreeing to anything optional."

**Decision required.**
- Lawyer: confirm the distinction and the wording on the signup form, the update prompt and Your data.
- Client: confirm marketing email stays off (D13). If it is switched on later, the lawyer checks the
  opt-in wording and the ePrivacy rules for email marketing (including the existing-customer
  exemption).

## 9. Whether separate professional agreements are required

**Current assumption.** Caretakers, vets and shelters accept the same terms of service as pet owners
today. Separate agreements have been drafted but are not shown in the app.

**Technical evidence.**
- `caretaker-agreement.md`, `vet-agreement.md` and `shelter-agreement.md`. Each flags its own data
  protection role.
- `terms-of-service.md` §11.
- The app supports more document kinds, but only `terms`, `privacy_notice` and `cookie_policy` exist
  today (`LegalDocumentKinds`).

**Decision required.**
- Lawyer: are separate agreements required, by data protection law (an Art. 28 DPA if Leash is a
  vet's or shelter's processor; an Art. 26 arrangement if joint controllers), by platform law (the
  Platform-to-Business Regulation's terms for business users), or by employment-status rules
  (caretakers)?
- Client: if they are, each kind becomes a new document type, accepted when a person takes on the role.
  That is a further development task.

## 10. Terms enforceability and liability

**Current assumption.** The draft terms describe the app's actual rules: requests, statuses, who can
cancel, how prices are calculated, the store's 30-day returns, and how Leash Plus is cancelled. The
liability section is entirely `[LAWYER]`.

**Technical evidence.**
- `terms-of-service.md`.
- The rules come from the code and from `web/src/lib/content/support-policies.ts`, which reads them
  from the code.

**Decision required.**
- Lawyer: the platform's role and liability (marketplace intermediary or provider of the services).
- Lawyer: the liability limits consumer law allows in each country.
- Lawyer: whether the terms are incorporated effectively (a checkbox, a link, and a record of the
  version).
- Lawyer: the reviews licence.
- Lawyer: suspension and termination wording under the Digital Services Act.

## 11. Consumer protection, cancellation and refund requirements

**Current assumption.**
- **Store.** Cancel until shipped (full reversal). A 30-day return for unopened, undamaged items. No
  return of opened food or dispensed prescription items.
- **Care bookings.** No money moves yet, so no fee or refund rule applies.
- **Vet consultations.** The fee is fixed at booking. The cancellation fee is not decided.
- **Leash Plus.** Cancel at any time; it runs to the end of the paid period. Refunds of unused time are
  not decided.
- Payments run in a demo mode.

**Technical evidence.**
- `terms-of-service.md` §§4–9 (each `[CLIENT DECISION REQUIRED]` is listed there).
- `OrderService.cs`, `MembershipServices.cs` and `PaymentLedger.cs` (refunds).

**Decision required.**
- Lawyer: the 14-day right of withdrawal for distance sales (Consumer Rights Directive) and its
  exceptions; the model withdrawal form; and how it fits with the store's own 30-day rule.
- Lawyer: withdrawal and early-start consent for services (care, consultations) and for the Leash Plus
  subscription; automatic-renewal and cancellation rules per country, including any "cancel button"
  requirement.
- Lawyer: price display (taxes included) and pre-contract information.
- Client: cancellation windows and fees for care and vet bookings; who is the seller of record; payouts;
  Leash Plus refunds and price changes.

## 12. Any country-specific requirements

**Current assumption.** None are built in. The app has a single language (English), a single age, and
the same documents everywhere. It can hold a separate version per language (`legal_documents.language`)
and a minimum age per country.

**Technical evidence.**
- `LegalPolicy` (`Legal:Language`, `Legal:MinimumAgeByCountry`).
- `legal_documents` is unique per (kind, language, version).

**Decision required.**
- Client: the launch countries and languages.
- Lawyer, for each country:
  - the language the documents must be in;
  - local data protection law on top of the GDPR (for example, employee data, or the age of consent);
  - the supervisory authority to name;
  - consumer-law differences;
  - imprint or legal-notice requirements (for example, Germany's Impressum);
  - veterinary and animal-rehoming rules;
  - tax-record periods (with the accountant, D3).

## 13. Staff access records: retention, and what an access request includes

**Current assumption.** Every admin screen that shows a person's data records who opened it, which
screen, every account it showed and when (`staff_access_log`). Kept **6 years**, the same as the audit
log (B6, proposed); nobody can change or delete a record before then. Admins read them. **They are not
included in a person's copy of their data** (Art. 15) today.

**Technical evidence.**
- `db/changes/014_staff_access.sql`; `StaffAccessLog.cs`; `PersonalDataMap` (`staff_access_log`).
- What is not recorded: what was typed in a search box (only that one was used, and the accounts it
  returned); direct database access (`docs/staff-data-policy.md` §5).

**Decision required.**
- Lawyer: the retention period (6 years proposed; the table refuses shorter without a schema change).
- Lawyer: whether an access request must include when and why staff consulted the person's data, and
  whether the staff member's identity is included. The Court of Justice addressed access-log data under
  Art. 15 in *Pankki S* (C-579/21, 2023); the lawyer to confirm what it requires here. The software can
  add the dates and screens to the export without the staff names.

## 14. Recording staff: notice to staff and employee representation

**Current assumption.** Staff are told in `docs/staff-data-policy.md` that their console reads are
recorded and reviewed by admins. No separate employee privacy notice exists.

**Technical evidence.** `docs/staff-data-policy.md` §4; `GET /admin/access-log`.

**Decision required.**
- Lawyer: whether recording and reviewing staff reads needs an employee privacy notice, a legitimate-
  interest assessment, and — in some countries — the agreement of employee representatives before it
  starts.
- Client: how often admins review the records, and who.

## 15. Breach notification: the authority, thresholds and messages

**Current assumption.** `docs/breach-runbook.md` follows Art. 33–34: notify the supervisory authority
within 72 hours of awareness unless the breach is unlikely to result in a risk; tell the people affected
without undue delay when the risk is high, unless an Art. 34(3) exception applies; record every breach.

**Technical evidence.** `docs/breach-runbook.md` (§2 clock, §6 risk assessment, §7 register, §5 message
to people); the investigation sources in Step 3.

**Decision required.**
- Lawyer: the lead supervisory authority (depends on where Leash is established, question 1) and its
  notification form.
- Lawyer: review the risk assessment template and the message to people.
- Lawyer: whether booking data revealing when a home is empty is weighed as a physical risk (§6).
- Client: the names in §0; a tabletop exercise before launch (§8).

## 16. Security of staff access

**Current assumption.** Staff sign in with a password; the console has **no second factor**. Each
person has a named account and the narrowest role (`docs/staff-data-policy.md` §2).

**Decision required.**
- Lawyer and client: whether Art. 32 requires a second factor for staff accounts before launch (they see
  everyone's data), or whether requiring staff to sign in with a Google account that enforces one is
  enough.

---

## Summary of blockers

| # | Blocks launch until | Who |
|---|---|---|
| 1 | Company details filled in; roles confirmed; DPO decided | Client, lawyer |
| 2 | Legal bases confirmed; legitimate-interest assessments written | Lawyer |
| 3 | Host chosen; transfer mechanisms and DPAs in place | Client, lawyer |
| 4 | Cookie exemption confirmed | Lawyer |
| 5 | Launch countries and age per country decided | Client, lawyer |
| 6 | Re-acceptance approach confirmed | Lawyer |
| 7 | Evidence sufficiency and D18 decided | Lawyer |
| 8 | Wording confirmed | Lawyer |
| 9 | Need for professional agreements decided | Lawyer |
| 10 | Liability and platform-role sections written | Lawyer |
| 11 | Consumer rules written; commercial policies decided | Client, lawyer |
| 12 | Country list and per-country requirements | Client, lawyer |
| 13 | Staff access retention; Art. 15 content decided | Lawyer |
| 14 | Staff notice and any employee-representation steps | Lawyer, client |
| 15 | Supervisory authority named; runbook reviewed; drill done | Lawyer, client |
| 16 | Second factor for staff decided | Lawyer, client |

When the lawyer approves a document, an admin publishes the approved text from **Admin → Legal**: a new
draft, the approved text, **Approved by a lawyer**, and a reference to the approval.
