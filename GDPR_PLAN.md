# Leash — GDPR plan

**Status:** revision 5 (2026-12-06). **All eight phases are built** (0–7;
see each phase below for what landed). **Production sign-off is not met**:
11 of the 19 lines of Part F are true in the software; the rest wait on the
host (U1), the lawyer, the accountant and two drills on staging.
`docs/gdpr-signoff.md` has each line, the evidence and who must act. It is
the roadmap the client, their lawyer and their accountant review; Part B
lists what each of them must decide.

**What this is.** A technical plan for making Leash able to meet its GDPR
obligations when hosted in the EU: what personal data the system holds and
where, the gaps found in the code, the controls that close them, and the
tests that prove each control. It runs in eight phases (0–7), each one
tested, walked and committed on its own.

**What this is not.** Legal advice, or a certification of compliance. Every
legal conclusion below is **provisional** until the client's lawyer
approves it. The privacy notice, terms, processor agreements, the choice of
legal bases and transfer mechanisms, and any data protection impact
assessment are the lawyer's documents; this plan makes the software able to
do what those documents promise.

### How to read the labels

| Label | Meaning |
|---|---|
| **[Confirmed]** | A technical finding checked against the code on 2026-11-28 (file named) |
| **[Assumption]** | Not verified; must be investigated before the phase that depends on it |
| **[Proposed]** | A technical control this plan recommends building |
| **[Default]** | A recommended setting the client may accept or change |
| **[Client]** | Needs the client's decision |
| **[Lawyer]** | Needs the lawyer's approval; the text here is provisional |
| **[Accountant]** | Needs the accountant's confirmation, per document type and country |

---

## Part A — where things stand

### A1. Already in place [Confirmed]

| | |
|---|---|
| Authorization in the API on every request | Personal data is only served to those allowed to see it (ARCHITECTURE §4) |
| Staff **changes** audited | `admin_audit_log`, mirrored as `admin.*` activity rows (`IAuditLog`) |
| Logs keep no secrets | Request log: no bodies, cookies or tokens; query values with secret-sounding names redacted (`QueryRedaction`). Error log: emails, tokens and keys scrubbed (`ErrorScrubber`) |
| Log retention | Requests 30 days, errors 90 days, hourly summaries 13 months (`TelemetryMaintenance`) |
| Rate-limit keys are pseudonymous | Emails and client addresses are salted and hashed before storage (`RateLimitService.SubjectKey`, `ClientKey`) |
| Verification and reset tokens stored hashed | `verification_tokens.tokenHash` |
| Webhook payloads purged | Processed or skipped Stripe events deleted after 90 days (`FulfilmentWorker` → `PurgeOldEventsAsync`) |
| Admin account deletion | `DeleteAsync` in `Services/AdminServices.cs` → `AdminRepository.SoftDeleteAsync`: scrubs the `users` row (name, email, phone, avatar, password hash, Google id, city, state, coordinates, Stripe id), revokes refresh tokens, clears IPs on the account's activity rows |
| One session cookie | `leash.session`, 30 days, HttpOnly (`AuthSetup.cs`); the cart sits in `localStorage` (`store/cart.ts`) and belongs to the service the visitor asked for |
| No uploads, no cache | No file upload endpoint, no object storage, no `IMemoryCache` / distributed cache in the API |
| In-house monitoring | Errors and traffic go to Leash's own database, not to a third-party service |

### A2. Gaps found in the code [Confirmed unless marked]

| # | Gap | Where | Why it matters |
|---|---|---|---|
| G1 | ~~No **self-service deletion**; only an admin can delete an account~~ **Closed in Phase 3**: `POST /me/erasure` with re-authentication, blockers and a 7-day window; the "Delete your account" page | `AdminController` `DELETE /admin/users/{id}` | Right to erasure (Art. 17) without asking |
| G2 | ~~Deletion scrubs **only the `users` row**.~~ **Closed in Phase 3**: an erasure job works every location the map says erasure changes (`ErasurePlan`, 24 database steps, Stripe, a verification step), and a test fails if a rule has no step. Pets (behaviour and feeding notes, vet name and phone), messages, reviews, booking and visit notes, order shipping details, adoption applications (household answers), notifications, refresh-token user agents, and caretaker/vet/shelter profiles (bios, licence, contact details) stay | `AdminRepository.SoftDeleteAsync` | Erasure must reach all of a person's data except what the law requires keeping, or another person legitimately needs |
| G3 | ~~**Audit summaries embed emails**~~ **Closed in Phase 3**: summaries name the account by id ("Suspended account u7"); `010_erasure.sql` rewrote the existing rows. — "Deleted the account formerly at {email}", "Suspended {email}", "Reactivated {email}", role and staff-role changes — in a log kept forever | `AdminServices.cs` (`user.delete`, `user.suspend`, `user.reactivate`, `user.verify`, roles) | A permanent log must not keep the identity of an erased person |
| G4 | ~~No **access or portability export**~~ **Closed in Phase 4**: "Your data" downloads a copy (HTML and JSON) or a portable file (JSON), built from the map at download time; staff answer the same through the privacy register | — | Art. 15 and Art. 20 |
| G5 | ~~**Google Fonts** and **Unsplash** images loaded from third-party hosts on every page~~ **Closed in Phase 1**: fonts bundled from Fontsource (`web/src/fonts.ts`), photos committed under `web/public/photos`, seed rewritten, CSP refuses other hosts | `web/index.html`, `web/src/lib/photos.ts` | Each page view sends the visitor's IP address to a third party. In 2022 a Munich court (LG München I) awarded a visitor damages against a site for exactly this with Google Fonts |
| G6 | ~~**Pet photos and avatars are free web addresses** a user types (up to 2,048 characters), shown to other users~~ **Closed in Phase 1** (client chose option 1): only Leash's own photos (`OwnImages`), Google's profile picture no longer used, existing rows rewritten by `009_own_images.sql` | `PetValidators.cs` (`PhotoUrl`), `UpdateUserRequest.AvatarUrl` | Any image host a user names learns the IP of everyone who views the profile — a tracking-pixel channel |
| G7 | ~~No record of **which terms or privacy notice** a person was shown or accepted~~ **Closed in Phase 2**: versioned documents (`legal_documents`), and a record of each acceptance, acknowledgement and consent with the exact version, time and source; no IP address | `users` has no such columns | Accountability (Art. 5(2)); consent proof where consent is used (Art. 7(1)) |
| G8 | ~~**Activity kept forever** (owner's decision, 2026-11-28) with IP addresses; summaries can hold **user-entered words** (a pet's name through `ActivityText.Literal`)~~ **Closed in Phase 5** (D7 approved 2026-12-05): security events 12 months, everything else 24 months (whole month partitions dropped), IP cleared at 90 days | `activity_events` | Storage limitation (Art. 5(1)(e)); IP removal alone does not make a row anonymous (Part B6) |
| G9 | ~~**Expired refresh tokens and old notifications** are never deleted~~ **Closed in Phase 5**: refresh tokens 7 days after expiry, verification tokens at expiry, notifications at 12 months (D10) | `refresh_tokens`, `notifications` | Storage limitation |
| G10 | ~~**Unclaimed guest accounts** never expire~~ **Closed in Phase 5** (D9): erased through the Phase 3 job 90 days after their last booking or visit ends | guest booking (STATUS §3-G) | Storage limitation |
| G11 | ~~The development mailer **logs whole emails**, reset and verification links included, and nothing stops it running in production when no Resend key is set~~ **Closed in Phase 1**: `LogMailer` logs recipient and subject only; outside Development the API refuses to start without a key unless `Email:Provider=none` (`EmailSetup`) | `Email/Mailers.cs` `LogMailer` | A reset link in a log is a working sign-in; email bodies are personal data |
| G12 | ~~People **cannot change their own email address**~~ **Closed in Phase 4**: `POST /me/email` with re-authentication; the new address is confirmed by a link sent to it, and the old address is told | `UpdateUserRequest` has no email | Right to rectification (Art. 16) |
| G13 | ~~**Staff reads are not audited**~~ **Closed in Phase 6**: every admin read that shows identifiable people — a person's page, lists, searches, a privacy request and its download, monitoring, an order opened by store operations — writes one staff access record (`staff_access_log`: who, which screen, every account shown, when); append-only in the database, 6 years, admins only | `AdminController` GETs; `AdminServices.GetAsync` writes no audit | Accountability for access to personal data (Art. 5(2), 32) |
| G14 | ~~**No age check** at signup or guest booking~~ **Closed in Phase 2**: an age box at signup, Google sign-up and guest booking, the age configurable (`Legal:MinimumAge`, per country, never below 13); the final age per country waits on the lawyer (D16) | auth and guest flows | Children's data (Art. 8) and contract capacity |
| G15 | **Caretaker background checks** have a status column and an audited admin action; whatever check sits behind it may involve criminal-record data | `caretaker_profiles.backgroundCheckStatus`, `professional.background_check` | Art. 10 data needs a specific legal basis. **[Assumption]** who runs the checks and what is kept is unknown |
| G16 | ~~**Webhook payloads** (email, address, card last four) are only purged where the fulfilment job runs, and kept 90 days~~ **Closed in Phase 5**: the retention job deletes them at 30 days in every deployment; the fulfilment job's purge is gone | `FulfilmentWorker` | Purge must run in every deployment; 90 days to be justified |
| G17 | **No backup or restore procedure** in the repository; the review server is IIS on a Windows PC. **Partly closed in Phase 5**: the deleted-accounts register, the restore gate and the runbook (`deploy/README.md`) are built and drilled locally; the backup system itself and the staging drill wait on **U1** | `deploy/` | Backups, their region, encryption, expiry and restore behaviour after deletion are undefined |
| G18 | ~~No list of **processors**, their regions or subprocessors~~ **Closed in Phase 6** as a document: `docs/processors.md` lists every recipient the code sends data to, what it sends, and for each the role, region, DPA, transfer mechanism and TIA — most cells still **[open]** for the owner (U1–U3, U5) and the lawyer. The Resend region is a dashboard setting (U2) | `appsettings`, `deploy/README.md` | International transfers (Art. 44+); Art. 28 contracts |
| G19 | ~~No **breach procedure** or breach register~~ **Closed in Phase 6** as a document: `docs/breach-runbook.md` — the clock, containment in Leash, investigation from the logs and staff access records, a risk-assessment template, a register template (kept outside the repository) and a tabletop drill. The drill itself waits for the client | — | Art. 33–34 |
| G20 | ~~Nothing stops a **new column, integration or file store** from going unhandled by export, erasure and retention~~ **Closed in Phase 0**: `PersonalDataMap` + `PersonalDataCoverageTests` fail the build on an unmapped column, integration, cookie, browser store or web package | `Leash.Core/Privacy/` | The root cause of G2, G3, G8–G10 |
| G21 | ~~**Sign-in tokens travel in URL query strings.**~~ Reset, verification and set-password links are `/reset-password?token=…` (and the other two). The frontend site's web-server access log (IIS W3C logs `cs-uri-query` by default), browser history and any proxy or tunnel record the raw token; an unexpired reset token in a log is a working sign-in. *Found in Phase 0.* **Closed in Phase 1**: links carry `#token=…`; the page reads it and wipes it from the address bar (`useLinkToken`); links already sent with `?token=` keep working until they expire | `EmailFlowService.cs` `TokenFragment`, `web/src/lib/linkToken.ts` | Security of processing (Art. 32); logs become credentials. The fragment was chosen over a token exchange: no server ever receives it. Access-log retention (U8) is still to set, for the links sent before |
| G22 | The **background-check action keeps a free-text staff note forever**: `SetVerificationAsync` writes `note` into `admin_audit_log.metadata`, and its summary embeds the email (G3). If checks involve criminal records (U4), this note is where Art. 10 data would land, with no retention and no Art. 10 basis. *Found in Phase 0, not fixed* | `AdminServices.cs` `SetVerificationAsync` | Art. 10; storage limitation. **Proposed**: once U4 is answered, drop the note for this action or limit it to a fixed list of outcomes (Phase 6), and apply B6 retention to it |

### A3. Architectural risks discovered [Confirmed]

1. **Soft-deleted users keep their id**, and ids are referenced by orders,
   payments, bookings, reviews, messages, activity and audit rows. That is
   intended (A16), but it means the id stays a key to everything retained;
   retained rows are pseudonymous, not anonymous, as long as Leash can link
   them (Part B6).
2. **Medical records belong to pets, not to appointments alone.** Deleting
   a pet deletes the vet's clinical entries with it; if vets must keep
   clinical records, the data model needs a decision (Part C3).
3. **The activity log is partitioned by month** (`activity_events`).
   Retention by month is therefore cheap (drop a partition) — a reason to
   prefer month-based retention for it (Phase 5).
4. **Monitoring logs and erasure interact**: request and error logs keep a
   user id for 30/90 days after an erasure. Acceptable if documented and
   kept within those periods; listed in Part C.
5. **One audit and activity log for everything** mixes security, business
   and administrative events; they need different retention (Part B6).

### A4. Unverified assumptions — investigate before the phase named

| # | Assumption | Before |
|---|---|---|
| U1 | The production host, database service, backup system (including point-in-time recovery) and their regions are not chosen yet | Phase 5, 6 |
| U2 | Whether the Resend account's sending domain is in an EU region, and Resend's subprocessors. *Phase 1 finding:* nothing in the code can set it — Resend picks the region when a sending domain is added in its dashboard (EU is `eu-west-1`, Ireland, per Resend's documentation), and the API endpoint is the same for every region. **Open for the owner**: add the domain in `eu-west-1` before setting `Email:ResendApiKey` (deploy/README.md §4) | Phase 6 |
| U3 | Which Stripe entity contracts with the client, and Stripe's role (processor vs independent controller) per purpose | Phase 6 |
| U4 | Who performs caretaker background checks and what is kept (G15) | Phase 0 |
| U5 | Where the development and support team access production from (remote access is a transfer if outside the EEA) | Phase 6 |
| U6 | Whether vets have a legal duty to keep clinical records, and for how long, in each launch country | Phase 3 |
| U7 | Whether shelters must keep adopter identity (animal-welfare traceability) in each launch country | Phase 3 |
| U8 | Infrastructure logs (IIS, reverse proxy, Cloudflare tunnel if used, host) and their retention | Phase 0, 6 |
| U9 | Whether any staff export personal data outside the app (spreadsheets, email) today | Phase 0 |

**Phase 0 findings (2026-12-03).** What the code answers is recorded below;
what only the owner knows is still open — the owner chose to continue Phase 0
on the recommended defaults and answer these later. The map records each one
as an open decision (`Decisions.U4`, `U8`, `U9`), so every rule that depends
on it is marked provisional.

| # | What the code shows | Still to answer (owner / client) |
|---|---|---|
| U4 | **No check is run by the app.** `caretaker_profiles.backgroundCheckStatus` is `verified`, `pending` or `none` (`BackgroundCheckStatuses`), set by hand by a `support` staff member through `PATCH /admin/professionals/…` (`SetVerificationAsync`). No vendor is called, no certificate or result is stored. The same action keeps an optional **free-text staff note** in `admin_audit_log.metadata`, forever (G22). Shelters and vets have the same status mechanism for registration and licence | **Open.** Who performs checks in practice (in-house, a provider), what they consist of (a criminal-record certificate?), and where any result is kept outside the app (email, a drive). Until answered the map classes the status as Art. 10 (`CriminalOffence`) and the audit metadata as possibly holding it |
| U8 | The API writes no log files: `stdoutLogEnabled="false"` in the IIS config, console logging only, errors captured to `error_events` (scrubbed). The review server is **IIS on a Windows PC**, made public with **Cloudflare quick tunnels** (`deploy/README.md`). IIS **W3C access logs are on by default and IIS never deletes them**; they record client IP, the URL **with its query string** — so every opened reset or verification link's token (G21) — and the user agent, for both sites. Cloudflare sees every request | **Open.** Whether W3C logging is left at the default on the review PC (location, fields, any clean-up task), whether `cloudflared` writes logs there, and what the production host will be (U1). Proposed: ≤ 30 days, query strings excluded or tokens moved out of URLs (G21) |
| U9 | **The app has no export, download or CSV feature** for personal data — no endpoint returns a file, and the admin console shows pages only. Staff can still copy from the screens; anyone with database credentials (pgAdmin on the review PC) can query everything | **Open.** Whether anyone keeps spreadsheets or emails of customer data, and who holds database credentials. The map lists "staff exports" as an external location with unknown retention; Phase 6's staff policy covers it |

---

## Part B — decisions needed

### B1. Roles: who is controller, processor or joint controller [Lawyer]

The roles depend on how each party actually uses the data, and they are not
the same for every provider. Provisional analysis:

| Party | Likely role for which processing | Agreement needed |
|---|---|---|
| **Leash (operating company)** | **Controller** for accounts, the marketplace, bookings, messaging, store orders, payments it takes, reviews, security and monitoring | Privacy notice; records of processing |
| **Pet owners** | **Data subjects.** They also enter other people's data (a vet's name and phone on a pet, household members in an adoption form), so the forms must say what not to enter | Terms of use |
| **Caretakers** | **Independent controllers** of what they receive to perform a booking (owner's details, pet care notes), receiving it from Leash at the owner's request; data subjects for their own account and profile | Provider terms with data-protection clauses |
| **Vets** | Two possibilities, to decide: (a) **independent controllers** of their clinical records, keeping them in Leash as a tool, with Leash their **processor** for those records (Art. 28 DPA from Leash to each vet); or (b) Leash controller of the record kept for the owner, the vet a recipient. Booking itself: Leash controller. Possibly **joint controllers** (Art. 26) for the visit summary | Depends on (a)/(b): DPA or joint-controller arrangement |
| **Shelters** | **Independent controllers** of their adoption decisions and adopter records; Leash controller for the platform side of an application, or processor if shelters manage applicants in Leash as their own tool | Shelter terms; DPA if processor |
| **Stripe** | **Processor** for payment processing on Leash's behalf and **independent controller** for its own fraud prevention and regulatory duties (Stripe's published position) | Stripe DPA (accepted in the dashboard); transfer basis per Part B5 |
| **Hosting, database, backups** | **Processor** | Art. 28 DPA |
| **Resend (email)** | **Processor** | Art. 28 DPA |
| **Google (sign-in)** | **Independent controller** of the Google account; sends Leash name, email and Google id when the person chooses | Disclosure in the privacy notice |

### B2. Processing purposes and legal bases [Lawyer — every row provisional]

Consent is **not** the basis for most of this; most processing is needed to
provide the service the person asked for (Art. 6(1)(b)), to meet legal
duties (6(1)(c)), or is in a legitimate interest that has to be balanced
(6(1)(f)).

| # | Purpose | Data | Subjects | Basis (provisional) | Art. 9 / 10? | Retention | Recipients | Consent? |
|---|---|---|---|---|---|---|---|---|
| P1 | Account, sign-in, sessions | name, email, password hash, Google id, sessions, last sign-in | owners, providers, staff, guests | 6(1)(b) | No | account life; then P-erasure | host, Google (if used) | No |
| P2 | Bookings and vet visits | dates, pets, notes, reason, symptoms, price, status | owners, guests, caretakers, vets | 6(1)(b) | **Possibly**, if free text mentions the owner's own health | Part C3 | the provider booked | No |
| P3 | Messaging between owner and provider | message text | owners, providers | 6(1)(b) | Possibly (free text) | Part C3 | the other party | No |
| P4 | Pet profiles and health records | pet details, care notes, vet contact, medical records | owners; vets as authors; third parties named | 6(1)(b) | **No** for animal health (not Art. 9); possibly incidental in free text | account life; vets per U6 | vets the owner books | No |
| P5 | Store orders and delivery | items, shipping name/address/phone, instructions | owners | 6(1)(b); 6(1)(c) for invoices | No | **[Accountant]** per document | host; carrier **[Assumption]** | No |
| P6 | Payments, refunds, Leash Plus | amounts, card brand and last four, provider ids | owners | 6(1)(b), 6(1)(c); fraud: 6(1)(f) | No | **[Accountant]** | Stripe | No |
| P7 | Adoption applications | household answers, experience, message, decision | applicants, shelter staff; household members (counts only) | 6(1)(b) (steps before a contract) — or 6(1)(f) **[Lawyer]** | Possibly (free text) | Part C3 (D6) | the shelter | No |
| P8 | Reviews and ratings | rating, comment, author, reviewed provider | owners, providers | 6(1)(f), **balancing test required** | Possibly (free text) | Part C3 (D5) | public | No |
| P9 | Provider verification | vet licence; caretaker background check status | vets, caretakers | 6(1)(f) or 6(1)(c); **Art. 10 basis needed** if criminal-record data is processed (G15) | **Art. 10 possible** | while a provider; **[Lawyer]** after | **[Assumption]** check vendor | No |
| P10 | Notifications and service email | email address, notice text | all users | 6(1)(b) | No | D10 | Resend | No |
| P11 | Security, abuse prevention, rate limits | IP, user agent, request log, sign-in events, hashed keys | all, including visitors | 6(1)(f) | No | Part B6 | host | No |
| P12 | Error monitoring and reliability | error events (scrubbed), user id, IP | all | 6(1)(f) | No | 90 days (review in B6) | host | No |
| P13 | Business activity log and staff audit | actor, subject, action, metadata, IP | all; staff | 6(1)(f); accountability (Art. 5(2)) | No | Part B6 | host | No |
| P14 | Admin business overview (leaderboards) | aggregates of bookings, earnings, spend per person | owners, providers | 6(1)(f) — internal analysis; **objection right applies** | No | computed, not stored | staff (admin) | No |
| P15 | Location search | owner city/coordinates; provider area | owners, providers | 6(1)(b) | No | account life | — | No |
| P16 | Privacy requests and support | request, identity check, correspondence | all | 6(1)(c) | No | D15 | host | No |
| P17 | Marketing email (**not active**) | email, preferences | users who opt in | **6(1)(a) consent** | No | until withdrawn | Resend | **Yes** |
| P18 | Optional non-essential cookies or analytics (**not active**) | device identifiers | visitors | **6(1)(a) consent** (ePrivacy) | No | per tool | the tool | **Yes** |
| P19 | Terms, notice and consent records (Phase 2) | which version was accepted, shown or consented to, when, from where; the age confirmed | everyone with an account, guests | 6(1)(b); 6(1)(c) with 5(2) and 7(1) to prove them | No | account life, then D18 | host | No |

### B3. Client decisions [Client unless marked]

| # | Decision | Recommended default |
|---|---|---|
| D1 | Deletion timing | **The person chooses**: "Delete now" or "Delete in 7 days" (an undo window). Either way the account is **restricted at once** (signed out everywhere, hidden from search, profile and listings withdrawn). A formal request received by support is not held for a window unless the person asks. Erasure must finish within **one month** of the request (Art. 12(3)); the window counts inside that month |
| D2 | What blocks self-service deletion | An accepted or in-progress booking or visit, an order not yet delivered, an active Leash Plus (cancel first), an open adoption application, a refund in progress. The page lists each one and how to clear it; support can override with a reason |
| D3 | Financial records of a deleted account | **[Accountant]** Keep orders, invoices, payments and refunds for the statutory period **per document category and per country** (in Germany the periods under HGB/AO differ by document type and were changed in 2025; other launch countries differ again — the accountant confirms each). Name and address kept only on those records, visible to finance staff only |
| D4 | A deleted account's messages | Bodies the person wrote become "Message deleted"; the other party keeps the thread, attributed to "Deleted account" |
| D5 | A deleted account's reviews | **Default: delete the comment text; keep the star rating** in the provider's average without an author. Keeping the text needs a documented legitimate-interest balancing test **[Lawyer]**: replacing the name does not anonymize a comment that describes a dated visit and the reviewer's pet |
| D6 | Adoption applications | Household answers erased **6 months after the decision** and at account deletion; the outcome (status, dates, pet) kept for the shelter's record per U7 |
| D7 | Activity log retention | **Replace "forever"** with per-category periods (B6). Needs the owner's sign-off: it reverses the 2026-11-28 decision |
| D8 | Inactive accounts | Warning email after **3 years** without sign-in; erased 30 days later unless the person signs in |
| D9 | Unclaimed guest accounts | Erased **90 days** after their last booking or visit ends, if never claimed |
| D10 | Notifications | Deleted after **12 months** |
| D11 | Export format | Access: a readable HTML summary + JSON of everything. Portability: JSON of the data the person provided (B4) |
| D12 | Processors and regions | All hosting, database, backups and email in the EU/EEA where available; every processor documented per Part B5 |
| D13 | Marketing email | **None for now.** If added: separate opt-in, off by default. *Phase 2: the consent record is built and the purpose is not offered (`Legal:Consents:MarketingEmail` false)* |
| D14 | Backups | Encrypted, EU/EEA, **35 days** maximum (30 days of daily backups plus the point-in-time window), isolated from production credentials; deletions replayed on restore (Phase 5) |
| D15 | Privacy request records | Kept **3 years** after the request is closed, to show how it was answered **[Lawyer]** |
| D16 | Minimum age | **18** for an account (contracts and payments); confirmed by a checkbox at signup and guest booking. Under-18s directed elsewhere **[Lawyer]** for each country's age rules. *Phase 2: built as a configurable age (`Legal:MinimumAge`, per country); unticked, nothing is created. What to tell an under-18 is open* |
| D17 | Owner coordinates | Stored rounded to about 1 km; search does not need more |
| D18 | Acceptance and consent records after an account is deleted **[Lawyer]** | **Deleted with the account** (built that way). The alternative — keep a minimal record (who, which version, when) for the limitation period of claims — needs the lawyer |

**Approved — D1, D2, D4, D5 and D6 at their recommended defaults
(2026-12-03).** The owner accepted the defaults above for the client's
Phase 3 questions; Phase 3 built them and closed them in `Decisions.cs`.
D5 keeps its default (delete the comment text), so no balancing test is
needed.

**Building on the recommended answers — D3, B1, U6, U7 (2026-12-03).** The
owner chose to build Phase 3 on these. They stay **open** in `Decisions.cs`
(every rule that depends on them is still marked provisional) until the
accountant and the lawyer confirm them:

- **D3 [Accountant]**: keep only invoice and payment data, visible to
  finance staff only, for each country's statutory minimum, configurable
  per country and document type (Germany: 8 years for invoices, 10 for
  ledgers). Phase 3 keeps the order and payment rows and drops the delivery
  note; the per-country periods and the finance-only view are Phase 5.
- **B1, vets [Lawyer]**: Leash is the controller of the pet's health record
  and deletes it with the owner's pets. A vet keeps the record the law
  requires in their own system; the terms must say Leash is not it.
- **B1, shelters [Lawyer]**: independent controllers of their own records.
- **U6 and U7**: the duty to keep clinical records or adopter identity sits
  with the vet or shelter, in their own records. Leash keeps only the
  pseudonymized appointment and adoption outcome.

**Decided — the image rule (G6), 2026-12-03.** The client chose **option 1**:
pet photos and avatars are Leash's own photos only, picked from the set the
app serves; a link to another site is refused with a clear message, and
existing links were replaced. Photo uploads (option 2) are a later, separate
decision — it would add a storage location, endpoints and a retention rule.
Built in Phase 1.

**Approved — D7 (2026-12-05).** The owner approved replacing "keep the
activity log forever" with the B6 periods, reversing the 2026-11-28
decision. **D8, D9, D10, D14 and D17** were built on their recommended
defaults at the same time and are closed in `Decisions.cs`. **D3** (finance
periods per country) and **B6's 6 years for staff actions** stay open for
the accountant and the lawyer; **U1** (the production host, database,
backups and region) is not chosen, so D14 is enforced by the backup system
only once there is one.

### B4. Access (Art. 15) and portability (Art. 20) are different [Lawyer]

- **Access** gives the person a copy of **all** personal data held about
  them, plus the purposes, recipients, retention and source (Art. 15(1)–(3)).
  It is limited only where it would adversely affect other people's rights
  (15(4)) — the other party's private notes, other people's contact details.
- **Portability** covers only data the person **provided** (directly, or by
  using the service), processed by **consent or contract**, by automated
  means, in a machine-readable format (Art. 20). It does not cover data
  Leash derived (ratings computed, activity summaries), staff notes, or
  processing on legitimate interest.
- The app offers both from the same request screen, as separate outputs
  (Phase 4).

### B5. International transfers and processors [Lawyer; most cells unknown today]

EU hosting does not mean every processing and access stays in the EU/EEA:
processors have subprocessors, and support access from elsewhere is a
transfer. Standard contractual clauses are one mechanism, not always needed
(adequacy decisions, including the EU–US Data Privacy Framework for
certified companies) and not always enough (a transfer impact assessment
and supplementary measures may be needed). The lawyer validates each row.

| Recipient | Purpose | Data sent | Region | Subprocessors | Remote access | DPA | Transfer mechanism | TIA |
|---|---|---|---|---|---|---|---|---|
| Host (API, web) | P1–P16 | everything | **U1** | **U1** | **U5** | to sign | none if EEA-only | if access outside EEA |
| Database + backups | all | everything | **U1** | **U1** | **U5** | to sign | as above | as above |
| Resend | P10 | recipient email, message text | **U2** (EU sending region available — verify) | **U2** | — | to accept | if US entity: DPF/SCCs **[Lawyer]** | **[Lawyer]** |
| Stripe | P6 | name, email, user id (`StripeProviders.cs`), payment data | Stripe's EU entity **U3**; US group transfers | Stripe's published list | — | Stripe DPA | DPF/SCCs **[Lawyer]** | **[Lawyer]** |
| Google sign-in | P1 | sign-in request; receives name, email, Google id (the profile picture is not used since Phase 1) | Google global | Google's list | — | n/a (independent controller) | disclosure **[Lawyer]** | — |
| ~~Google Fonts, Unsplash~~ | (none needed) | visitor IP | US | — | — | none | **removed in Phase 1** (G5); the CSP refuses them | — |
| Development and support team | maintenance | whatever they access | **U5** | — | **U5** | staff/contractor terms | if outside EEA: mechanism **[Lawyer]** | **[Lawyer]** |
| Carrier (store delivery) | P5 | shipping details | **[Assumption]** — not integrated in code | — | — | — | — | — |

### B6. Retention by log category [Proposed; Client + Lawyer]

**Does a row stay personal after its IP is removed? Yes.** `actorUserId` and
`subjectUserId` point to accounts; `requestId` links to the request log for
30 days; `metadata` and `summary` can hold prices, dates, pet names and
other details that single a person out. Even after an erasure the id still
links to retained financial records. So each category needs a period and a
written reason; "forever" needs a documented justification, and none is
proposed here.

| Category | Examples | Current | Proposed | Reason |
|---|---|---|---|---|
| Security events | sign-in, sign-out, password reset, email verified, Google linked | activity, forever | **12 months**, IP cleared at 90 days | investigate account takeover and abuse |
| General user activity | bookings, visits, pets, messages sent, reviews, orders placed | activity, forever | **24 months**, then the month partition dropped | support and dispute history |
| Administrative actions | `admin.*` activity, `admin_audit_log` | forever | **6 years** **[Lawyer]**, summaries without emails or names (G3) | accountability for staff actions |
| Financial audit records | orders, order events, payments, refunds, subscriptions | kept | **D3** per document | legal retention |
| API request log | every call | 30 days | **30 days** (keep) | security and reliability |
| Error log | errors and crashes | 90 days | **90 days** (keep; review to 30 once stable) | fixing faults that recur slowly |
| Hourly API summaries | counts per route, no person | 13 months | 13 months (keep) | no personal data |
| Webhook payloads | Stripe events | 90 days, one instance | **30 days**, every deployment (G16) | replay window |

Built in Phase 5 (`RetentionRules`), D7 approved 2026-12-05. The security
category is the whole `auth` category. The 6 years for staff actions is
the recommended answer and stays open for the lawyer.

---

## Part C — the personal data map

### C1. Four kinds of record

Erasure treats a record differently depending on whose it is:

1. **Account-owner data** — only about the person (their profile, pets,
   notifications). **Deleted** or scrubbed.
2. **Shared operational records** — a booking, a visit, a message thread:
   the other party needs them to run or account for their service.
   **Kept, with the erased person pseudonymized** ("Deleted account") and
   their own free text removed, for a limited period.
3. **Legally retained financial records** — orders, invoices, payments,
   refunds. **Kept for D3**, restricted to finance staff, then erased.
4. **Records involving other people's rights** — reviews about a provider,
   a vet's clinical notes, a shelter's adoption decision. **Decided per
   record type** (C3), by balancing the erased person's rights against the
   other party's.

### C2. Where personal data lives — beyond PostgreSQL

| Location | What | Covered by | Erasure | Retention |
|---|---|---|---|---|
| PostgreSQL tables | C3 | schema coverage test (Phase 0) | C3 rules | C3 / B6 |
| **Backups and point-in-time logs** | copies of everything | the deleted-accounts register (its own database) + the restore gate, built in Phase 5; the backup system is **U1** | expire (D14); erasures replayed on restore (`--reconcile-restore`) | D14, 35 days, once U1 is chosen |
| **Deleted-accounts register** (Phase 5) | ids of erased accounts, the erasure job, the payment provider's reference until it is deleted | `ConnectionStrings:Register`, a database of its own | ids expire | backup window + 30 days; id only while D3 finance records are kept |
| **Emails sent** | recipient, text with names and links | Resend records **U2** | cannot recall sent mail; Resend logs per its retention | Resend setting **U2** |
| **Reset and verification links** | in emails and (Development only) responses; in the URL fragment since Phase 1, so no server log receives them (G21) | tokens hashed in DB; `LogMailer` logs recipient and subject only (Phase 1) | tokens deleted on use/expiry | token expiry |
| **Application logs** (stdout, `ILogger`) | messages; errors also captured to DB | IIS `stdoutLogEnabled="false"` [Confirmed]; host logs **U8** | expire | **U8**, ≤ 30 days proposed |
| **Infrastructure logs** (proxy, tunnel, host) | IPs, URLs | **U8** | expire | ≤ 30 days proposed |
| **Stripe** | customer (name, email, user id), payments | Stripe dashboard/API | delete customer when D3 allows (Phase 3 outbox) | Stripe's own duties |
| **Google** | sign-in events | Google | not Leash's to erase | — |
| **Browser storage** | cart (`localStorage`), session cookie | `store/cart.ts`, `AuthSetup.cs` | cleared on sign-out (cookie); cart local only | cookie 30 days |
| **Generated exports** (Phase 4) | full copy of a person's data | **not stored**: built from the database each time it is downloaded | nothing to delete | the download link: 7 days |
| **Temporary files** | none today [Confirmed: no temp-file code] | Phase 0 check for new ones | — | — |
| **Uploads / object storage** | none [Confirmed]. Client chose **option 1** (Phase 1): pictures are Leash's own photos only, until an upload service is decided | `OwnImages` + CSP | — | — |
| **Staff exports outside the app** | **U9** | staff policy (Phase 6) | — | — |
| **Cache** | none [Confirmed] | Phase 0 check | — | — |

**The schema test alone is not proof.** Phase 0 adds a declared list of
external locations (above) to `PersonalDataMap`, a test that every
configured integration has an entry, and a release checklist for what no
test can see (backups, host logs, staff practice).

### C3. Tables — what export, erasure and retention do

**Bold** = changed by this plan. Free text is marked ✎: it may name other
people or reveal health, so it is never kept "anonymized" by default.

| Table | Kind | Personal data | Export | Erase on deletion | Why |
|---|---|---|---|---|---|
| `users` | 1 | name, email, phone, avatar link, city/state, coordinates, Google id, Stripe id, last sign-in; `suspendedReason` ✎ | access + portability (no hash) | scrub (as today) **+ `suspendedReason`** | account-owner data |
| `pets` | 1 | name, breed, dob, weight, photo link, allergies, medications ✎, behaviour ✎ and feeding ✎ notes, **vet name and phone (a third party)** | access + portability | **delete**, except pets in an active adoption | owner's data |
| `medical_records` | 4 | the pet's history, title ✎, details ✎, author | access (owned pets) | **owner-entered: delete with the pet. Vet-authored: per B1/U6** — if vets are controllers with a duty to keep clinical records, detach from the deleted owner and keep for the vet's period; otherwise delete | vet's legal duty may override |
| `bookings` | 2 | dates, pets, service, notes ✎, price, status | access + portability | **owner pseudonymized; `notes` blanked**; kept for the caretaker's records for D3, then anonymized | caretaker needs history and income record (paid offline) |
| `vet_appointments` | 2 / 4 | dates, pet, mode, reason ✎, symptoms ✎, notes ✎, fee | access + portability | **owner pseudonymized; reason, symptoms, notes blanked unless part of the vet's clinical record (U6)** | as above; clinical record decision |
| `messages` | 2 | body ✎, sender, read time | access (sent and received; the other party shown by display name) | **own bodies → "Message deleted"** (D4) | the other party keeps their side of the thread |
| `reviews` | 4 | rating, comment ✎, author, subject | access (written ones) | **comment deleted, rating kept without author** (D5 default) | name removal does not anonymize free text |
| `orders` | 3 | ship name, address, phone, instructions ✎ | access + portability | **kept (D3), finance-only; `deliveryInstructions` blanked** | legal retention |
| `order_items`, `order_events` | 3 | what was bought; status history | access | kept with the order | legal retention |
| `payments`, `refunds`, `subscriptions` | 3 | amounts, card brand and last four, provider ids; refund `note` ✎ / `reason` ✎ (staff) | access (no provider secrets) | **kept (D3)**; refund notes reviewed for identifying text; Stripe customer deleted via outbox when D3 allows | legal retention |
| `adoption_applications` | 4 | household counts, home, hours alone, notes ✎, experience ✎, message ✎, decision note ✎ | access + portability | **answers and texts erased** (D6); outcome kept for the shelter per U7 | shelter's record vs applicant's privacy |
| `adoption_listings` | 1 (shelter) | story ✎, notes ✎, city, coordinates | access (shelter) | closed and deleted with the shelter profile | shelter's own data |
| `caretaker_profiles`, `vet_profiles`, `shelter_profiles` | 1 | bio ✎, licence number, clinic phone; shelter email, phone, address | access + portability | **deleted**, with pricing and availability; listings closed. Reviews **about** an erased provider deleted with the profile | provider's own data |
| `pricing_entries`, `availability_days`, `vet_availability_days` | 1 | rates, open days | access | **deleted** with the profile | provider's own data |
| `notifications` | 1 | title, body (names) | access (last 12 months) | **deleted** | account-owner data |
| `notification_outbox` | 1 | `lastError` (may name an address) | — | **deleted** with the notification | operational |
| `refresh_tokens` | 1 | user agent | — | **deleted** | no further use |
| `verification_tokens` | 1 | email (`identifier`), hashed token | — | **deleted** | no further use |
| `rate_limit_hits` | 1 | salted hash of email or IP [Confirmed] | — | left to expire with the window | already pseudonymous, minutes long |
| `activity_events` | 2 | actor, subject, IP, metadata, summary (may hold user-entered words) | access (own rows; other parties by display name; no other person's IP) | **IP cleared (as today) + user-entered literals in summaries replaced**; rows then follow B6 | operational history for a limited time |
| `admin_audit_log` | 2 | actor, target, IP, summary, metadata (staff `note`, `reason`) ✎ | — (staff record; on request, the parts about the person per 15(4)) | **summaries rewritten without email or name (G3)**; rows follow B6 | accountability |
| `api_requests` | 2 | user id, IP, user agent, path, query (redacted) | access on request (DSAR) | left to expire (30 days) | short, security |
| `error_events` | 2 | user id, IP, user agent, scrubbed message ✎ | access on request | left to expire (90 days) | short, reliability |
| `error_groups` | — | `resolvedBy` (staff id) | — | — | staff record |
| `webhook_events` | 3 | Stripe payloads (email, address, last four) | — | left to expire (B6: 30 days) | short, replay only |
| `system_settings` | — | `updatedBy` (staff id) | — | — | staff record |
| `plans`, `products` | — | none | — | — | not personal |
| `api_stats_hourly` | — | none | — | — | aggregates |

### C4. The map's model — as planned (now built: see Phase 0)

The model below was the proposal. The built one is in
`API/src/Leash.Core/Privacy/` and refines it: `Shape` (what a value looks
like, checked against the column's type, so free text cannot hide);
`MayContain` (other people, a person's health, criminal-offence data —
incidental content of free text, kept apart from `DataClass`); purposes and
decisions as typed references (`Purposes.P4`, `Decisions.D3`), so a typo does
not compile and an open decision makes a rule provisional; `Triggers` on
external locations (config keys, hosts, HTTP clients, cookies, browser
storage, web packages) that the coverage test finds in the source; and
`Keep` as an erasure rule for columns that stay with their row.

```csharp
// Illustrative. Phase 0 decides the final shape.
enum DataClass {
    NotPersonal,          // catalogue, plans, aggregates
    Personal,             // ordinary personal data
    SpecialCategory,      // GDPR Art. 9 (health of a person, etc.) — rare here, mostly incidental in free text
    CriminalOffence,      // GDPR Art. 10 (background checks, if any)
    Credential,           // password hashes, token hashes — never exported
    ConfidentialBusiness  // not personal (prices, provider ids at Stripe) but restricted
}
enum RecordKind { AccountOwner, SharedOperational, LegalFinancial, OthersRights, NotApplicable }
enum ExportRule { None, Access, AccessAndPortability }
enum ErasureRule { Delete, Scrub, Blank, Pseudonymize, RetainLegal, ExpireOnly, NotApplicable }

record DataLocation(string System, string Name);   // ("postgres", "pets.behaviorNotes"), ("stripe", "customer"), ("backups", "daily")

record PersonalDataRule(
    DataLocation Location,
    DataClass Class,
    RecordKind Kind,
    string[] Purposes,             // "P4"
    string LegalBasis,             // "6(1)(b)" — provisional until approved
    string[] Subjects,             // "owner", "vet", "third party"
    bool FreeText,                 // ✎ — never treated as anonymous
    ExportRule Export,
    ErasureRule Erasure,
    string Retention,              // "account life", "B6:security", "D3:invoice"
    string? LegalRetentionException,
    string Owner,                  // the module or team responsible
    string? Processor);            // "Resend", "Stripe", null
```

---

## Part D — the phases

Estimates: **S** under a day, **M** one to two days, **L** three to five
days, **L+** more than a week. They cover building, tests, walk and docs in
this codebase; they exclude the lawyer's and accountant's time.

| Phase | Was | Now | Why it changed |
|---|---|---|---|
| 0 Inventory and guardrails | S–M | **M** | non-database locations, purposes, roles, DPIA screening |
| 1 Third-party leaks, safe defaults | S | **S–M** | user-supplied image links (G6), CSP |
| 2 Notices, acceptances and consents | M | **M** | separate records for terms, notice, consent |
| 3 Erasure | L | **L+** | durable, resumable jobs; shared-record rules; verification |
| 4 Rights workflow | M | **L** | DSAR register, rectification, restriction, objection |
| 5 Retention, backups, tombstones | M | **M–L** | deletion register outside the database, restore gate, drill |
| 6 Security and operations | S–M | **M** | transfers, staff read auditing, breach procedure and drill |
| 7 Walk and sign-off | S | **S–M** | restore drill and load test included |

Dependencies: 0 first. 1 can run alongside 0. 2 needs the lawyer's notice
and terms (drafts are enough to build). 3 needs 0 and decisions D1–D6. 4
needs 0 and the restriction state from 3. 5 needs 3 and U1 (backup system).
6 needs U1–U5. 7 last.

---

### Phase 0 — inventory and guardrails · M · no behaviour change · ✅ done 2026-12-03

1. **Objective.** One authoritative map of every personal-data location,
   enforced by tests, so no later change can silently skip export, erasure
   or retention (G20).
2. **Scope.** All tables and columns; the external locations of C2;
   purposes (B2) and roles (B1) as references; DPIA screening.
3. **Tasks.** Build `PersonalDataMap` (C4) in `Leash.Core/Privacy/` with a
   rule for every column and every external location. Investigate U4, U8,
   U9 and record the answers. Write the DPIA **screening** (location data,
   possible Art. 10 data, monitoring of users, scale) for the lawyer to
   decide whether a full DPIA is required. Generate
   `docs/personal-data.md` (records-of-processing draft) from the map.
4. **Database.** None.
5. **API.** None.
6. **Frontend.** None.
7. **Security.** The map and generated documents hold no personal data.
8. **Tests.** `PersonalDataCoverageTests`: every column in
   `information_schema` of the test database has a rule (fails otherwise);
   every rule names an existing column (no stale rules); every free-text
   column is `FreeText`; every configured integration section
   (`Email:*`, `Payments:*`, `Auth:Google:*`, any new `HttpClient` base
   address) has an external-location rule; no `Credential` column is
   exportable.
9. **Walk.** Review the generated document with the client.
10. **Acceptance.** All tests pass; adding a column or an integration
    without a rule fails the build; DPIA screening delivered.
11. **Dependencies.** None. Decisions are referenced, not required.

**✅ Done 2026-12-03 — what landed.** No behaviour change: no schema change,
no endpoint, nothing the running app reads.

- **`API/src/Leash.Core/Privacy/`**: `Vocabulary.cs` (`DataClass`,
  `RecordKind`, `ExportRule`, `ErasureRule`, `Shape`, `MayContain`,
  `Subject`); `Purposes.cs` (P1–P18 of B2, plus `OPS` for non-personal
  bookkeeping and `NONE` for disclosures no purpose needs — G5, G6);
  `Decisions.cs` (B1 for vets and shelters, D1–D17, B6, U1–U9, each open);
  `PersonalDataRule.cs` (the rule and the per-table builder — every column
  named, no wildcards); `PersonalDataMap.cs` (**474 columns in 37 tables**,
  in schema order); `PersonalDataMap.External.cs` (**19 locations** outside
  PostgreSQL, from C2, with the source triggers that reach them);
  `PersonalDataChecks.cs` (the checks, as pure functions);
  `PersonalDataDocument.cs` (renders `docs/personal-data.md`).
- **`PersonalDataCoverageTests`** (24 tests): every column in the test
  database's `information_schema` has a rule (partitions excluded — their
  columns are the parent's); no rule names a missing column; one rule per
  location; each shape fits its column's type; free-text columns are flagged
  (by name, with a written reason to opt out); no credential or hash is
  exportable; rules are consistent (personal data has an erasure answer,
  portability only on contract or consent, every rule has a purpose and a
  subject); only the plan's purposes and decisions are referenced; Art. 9,
  Art. 10, credentials and confidential business data stay distinct; every
  personal rule is provisional; **every integration found in the source** —
  `Email:*`, `Payments:*`, `Auth:Google:*` keys, `AddHttpClient`
  registrations, absolute hosts in the API and the web app, cookies the API
  names, browser storage keys, and **every web dependency** — has an
  external location, and none names an integration that is gone. **Each check
  has a proof test** that breaks a copy of the map (or adds a fake column or
  integration) and asserts the check reports exactly that.
- **`PersonalDataDocumentTests`** (3): the committed `docs/personal-data.md`
  equals the rendering of the map (`UPDATE_PRIVACY_DOCS=1 dotnet test
  --filter PersonalData` rewrites it); it names every column, location,
  purpose and decision; it is deterministic and holds no personal data.
- **`docs/personal-data.md`** — the records-of-processing draft for the
  lawyer, generated. **`docs/dpia-screening.md`** — the screening, written by
  hand, provisional: on current facts two EDPB criteria are met or arguably
  met (systematic monitoring; sensitive or highly personal data), scale
  unknown — it points towards a DPIA or a reasoned decision not to, for the
  lawyer.
- **U4, U8, U9** investigated in the code and recorded in A4; the owner's
  answers are still open. **G21** and **G22** found and recorded in A2, not
  fixed.

**Revised assumptions and departures from the plan:**

- The map also guards the **web app** (third-party hosts, browser storage,
  every npm dependency), not only API configuration: C2 covers the browser,
  and a new SDK in `web/package.json` is the likeliest way a third party
  arrives. A dependency must be listed as sending nothing
  (`WebPackagesThatSendNothing`) or named by an external location.
- **Vet licence and shelter registration numbers are access-only, not
  portable**: their purpose (P9, verification) rests on legitimate interest,
  and Art. 20 covers only contract or consent. The consistency check caught
  the first draft offering them for portability.
- **The background-check status is classed Art. 10** until U4 says otherwise
  — the conservative reading of G15.
- **C3's refund `reason` is a code, not free text** (`RefundReasons`); the
  free text is the staff `note`.
- **`order_events.location` holds part of the shipping address** (the
  fulfilment job writes city and state; staff may type more), so it is
  personal data kept with the order (D3).
- The plan's "temporary files" and "cache" checks are recorded as external
  locations stating "none", rather than as code scans: there is no temp-file
  or cache code to scan for, and a new `IMemoryCache` would arrive with a
  review, not a config key. Phase 6's privacy-by-design checklist covers them.

### Phase 1 — third-party leaks and safe defaults · S–M · ✅ done 2026-12-03

**What landed** (the plan as written follows this block):

- **Fonts** (G5): Space Grotesk, Inter and IBM Plex Mono from Fontsource
  packages, imported in `web/src/fonts.ts` (Latin and Latin Extended, the
  same weights as before). Vite bundles the font files into `/assets`; the
  Google Fonts links in `index.html` are gone.
- **Photos** (G5): all 45 photos the app used, downloaded once from Unsplash
  at a fixed crop and committed under `web/public/photos` (named by their
  Unsplash id, 3.6 MB), with 120×120 thumbs for the pet form's picker.
  `photos.ts` builds `/photos/<id>.jpg`; the seed holds the same paths.
- **The image rule** (G6, client option 1): `OwnImages.IsAllowed` accepts
  `/photos/<name>.jpg` or empty, and nothing else. It applies to `photoUrl`
  (create and edit) and `avatarUrl`, with the message "Choose one of Leash's
  photos. Pictures from other websites can't be used." New accounts, Google
  accounts and guest pets get one of our photos (`Avatars`); **Google's
  profile picture is no longer requested or stored.**
- **Existing data**: `db/changes/009_own_images.sql` (data only) rewrites
  every avatar and pet photo to one of ours — Unsplash links to our copy,
  anything else to the default headshot (the same hash `Avatars` uses) or the
  species photo. Tested against a pre-Phase-1 database.
- **Stripe.js** loads only on the card step: `@stripe/stripe-js/pure`, so
  importing the checkout chunk no longer injects it. With the demo provider
  it never loads.
- **Mailer** (G11): `LogMailer` logs recipient and subject only. Outside
  Development with no `Email:ResendApiKey` **the API refuses to start**
  unless `Email:Provider=none` says so (`EmailSetup`); the review server
  needs that line (deploy/README.md §4). `AddLeashCore` now takes the
  environment name.
- **Tokens out of URLs** (G21): emailed links are `/reset-password#token=…`
  (and verify-email, set-password). `useLinkToken` reads the fragment, falls
  back to `?token=` for links already sent, and wipes it from the address
  bar. The web error reporter already sent path and query only.
- **Content-Security-Policy** in `web/public/web.config` (the IIS frontend
  site): scripts, styles, fonts and images from this site only, plus Stripe;
  `frame-ancestors 'none'`, `object-src 'none'`. `connect-src` is open
  (`https:` and localhost) because the API's address is set per server in
  `config.js` after the build. `.woff2` gets a MIME type for older IIS.
- **Resend region** (U2): not settable in code — see A4. Owner action.
- **The map**: the `google-fonts`, `unsplash` and `user-image-hosts`
  locations are gone; `email`, `app-logs`, `infrastructure-logs`, Stripe.js,
  Google and `resend` (now also triggered by `Email:Provider`) describe the
  new behaviour; the three font packages are listed as sending nothing.
  `docs/personal-data.md` regenerated.
- **Tests** (+47): `ThirdPartyLeakTests.cs` — the image rule (16 refused
  forms: other hosts, `//host`, `data:`, `javascript:`, query strings,
  traversal…), every photo the app names exists as a file, no third-party
  font or image host left in the web app, seed or API, Stripe imported only
  from `/pure`, fonts bundled; through the API, foreign photos and avatars
  refused on create and edit; every picture in the seeded database is ours;
  `009` brings a pre-Phase-1 database into line; the mailer's start-up rule
  in each environment and that it never logs the body.
  `WebSecurityPolicyTests.cs` — each CSP directive, and that no directive
  for loaded resources allows any host. A Google sign-in gets our photo.
- **Walk**: headless Chrome over 20 public pages (home, sign-in pages, the
  reset and verify pages with a `#token`, search, caretaker, vets, store,
  product, cart, adopt, listing, shelter, Plus, support, pet health, 404),
  recording every request in a net log: the pages contacted only the
  frontend, the API and Vite's reload socket. 120 photo and every font
  request went to our own site. The only other host seen under the pages'
  context, `content-autofill.googleapis.com`, is Chrome's own autofill
  service — it disappears with that Chrome feature off. The verify page
  sent its fragment token in the POST body; the API's request log shows an
  empty query string.

**Revised assumptions and departures from the plan:**

- Fonts come from **Fontsource packages bundled by Vite**, not hand-copied
  files in `web/public/fonts/`: versioned, licensed, and served from `/assets`
  on our own origin just the same.
- The image rule is a **path pattern** (`/photos/<name>.jpg`), not a list of
  allowed hosts or files: there is no host to allow, and a pattern keeps
  existing pets editable. A matching path with no file is a broken image on
  our own site, which leaks nothing.
- The plan said "Database: None". Existing rows **did** hold foreign links
  (every seeded avatar and pet), so a data-only change script was needed;
  `petapp.sql` changes only by its journal row.
- **G21 was added to the scope** (found in Phase 0); the fragment was chosen
  over a token exchange because no server ever receives a fragment.
- The CSP is an **IIS header**, not a `<meta>` tag: a meta CSP would break the
  Vite dev server's inline scripts, and `frame-ancestors` works only as a
  header. It applies wherever `web.config` does (the IIS frontend site); a
  different host must set the same header.
- **Resend's EU region** cannot be set from code; it stays an owner action
  (U2).

1. **Objective.** No visitor data reaches a third party without need.
2. **Scope.** G5, G6, G11, U2.
3. **Tasks.** Serve fonts from `web/public/fonts/` and remove the Google
   Fonts link. Replace Unsplash images in the SPA and seed with files we
   serve. Decide user images (G6): **[Default]** accept only images from
   Leash's own hosts (the seeded set) until an upload service exists; a
   pasted foreign link is refused with a clear message. Load Stripe.js only
   on checkout. Outside Development, refuse to start without a real mailer
   (as `Payments:Provider=stripe` refuses without a key); in Development log
   recipient and subject only. Set Resend's EU region (U2). Add a
   Content-Security-Policy listing only our hosts and Stripe.
4. **Database.** None (existing foreign image links in data are rewritten by
   a one-off script if any exist outside the seed **[Assumption]**).
5. **API.** Validators for `photoUrl`/`avatarUrl` restrict hosts.
6. **Frontend.** Fonts, images, CSP meta or header.
7. **Security.** CSP blocks unlisted script and image hosts.
8. **Tests.** Validator tests for image hosts; a test that no
   `images.unsplash.com`/`fonts.googleapis.com` remain in `web/` or the seed;
   mailer refuses in Production without a key.
9. **Walk.** Headless load of every public page recording network
   requests: only our hosts, and Stripe on checkout.
10. **Acceptance.** As tested; walk shows no third-party requests.
11. **Dependencies.** U2; client approval of the image rule.

### Phase 2 — notices, acceptances and consents · M · ✅ done 2026-12-05

**What landed** (the plan as written follows this block). Built without
waiting for the lawyer: every document is a draft marked **DRAFT — PENDING
LEGAL REVIEW**, and the open questions are in
`docs/legal/lawyer-review-checklist.md`. The full account is
`docs/legal/PHASE_2_COMPLETION_REPORT.md`.

- **Database** — `db/changes/013_legal.sql`:
  - `legal_documents`: kind (`terms`, `privacy_notice`, `cookie_policy`),
    language, version (set when published), title, Markdown text, status
    (`draft`/`published`), `legalReview` (`pending`/`approved`) with an
    `approvalReference` (required when approved), `materialChange`,
    `changeSummary`, `effectiveAt`, who drafted and published it. A
    published row is **frozen by a trigger**: no UPDATE or DELETE, by anyone.
  - `terms_acceptances` and `notice_acknowledgements`: person, document,
    version, time, source, and (terms) the age confirmed. One row per
    person per version. **No IP address.**
  - `consents`: person, purpose, the notice version in effect, granted and
    withdrawn times and sources. At most one open consent per purpose; a
    withdrawn one is kept.
- **Seed** — `db/devseed/D002_legal_documents.sql` (generated by
  `legal-seed.mjs` from `docs/legal/`): version 1 of each document,
  published pending review, accepted by every seeded account. Dev and test
  only; a real server publishes from Admin → Legal.
- **The rules** — `LegalService`, `LegalPolicy` (`Legal:*`):
  - The **current** version is the newest published one in effect; the
    **required** one is the newest *material* one in effect. Scheduled,
    current and superseded are worked out from the dates, not stored.
  - Signup, Google sign-up and guest booking send the versions the form
    showed and the age box; they are checked (409 `documents_changed` if
    either moved on) and recorded **in the same transaction** as the
    account or the booking. A guest's acceptance goes on the guest record.
    A new Google account is not created without them (`/signup?error=GoogleAgreement`).
  - **The terms gate** (`[RequiresCurrentTerms]`): creating a booking, an
    appointment, an order, a membership checkout or an adoption application
    answers 409 `terms_required` until the required terms are accepted.
    Nothing else waits — reading, cancelling, messaging, and every privacy
    right.
  - `GET/POST /me/legal` (the update prompt), `GET /me/consents`,
    `PUT /me/consents/{purpose}`; public `GET /legal/current`,
    `/legal/{kind}?version=`, `/legal/{kind}/versions`.
  - **Consents**: marketing email (P17) and optional cookies (P18) exist
    but are **not offered** (D13; `Legal:Consents:*` false). Granting one
    that is not offered is refused; withdrawing always works.
- **Admin** — `/api/v1/admin/legal…`: privacy staff read (versions, who
  still owes the current ones, one person's records); **only admins**
  draft, edit, delete drafts and publish. Publishing needs an explicit
  `legalReview`; `approved` needs a reference. Audited as `legal.draft`
  and `legal.publish`. The web console's **Legal** tab and editor.
- **Web** — public pages `/legal/terms`, `/legal/privacy`,
  `/legal/cookies` with every version; footer links; the terms and age
  boxes on signup (email and Google) and on both guest bookings; the update
  prompt (`LegalUpdatePrompt`, opened again by any `terms_required`);
  consents and the acceptance history under Your data; a "Terms and
  consents" panel on the admin user page. A small Markdown renderer, no
  new package. The support page's privacy and deletion answers corrected.
- **Map and decisions** — P19 (the records), D18 (what happens to them
  after deletion: deleted with the account, lawyer to confirm); erasure
  deletes the three record tables; the copy of your data includes them.
- **Legal drafts** — `docs/legal/`: privacy notice, terms of service,
  cookie policy, caretaker, vet and shelter agreements, the lawyer review
  checklist (12 questions, each with the assumption, the evidence and the
  decision needed).
- **Tests** (+36 new: 1526 passing, ~21 min): `LegalEndpointTests` and
  `LegalServiceTests` — published versus draft visibility, signup records
  the exact versions, the age and no consent, an incomplete agreement
  creates nothing (age, terms, notice, a stale version), guest acceptance
  on the guest record, Google sign-up refused without the agreement and
  recorded with it, new terms hold new bookings until accepted with both
  acceptances kept and a repeat recording nothing, corrections not asked
  again, a new notice acknowledged without blocking, a scheduled version
  owed by nobody, the age re-confirmed when never given, anonymous callers
  refused on every route, customers, ops and support+finance refused every
  admin action, publishing needs an explicit review status and is audited,
  a published row refused by the API and by the database, drafts from the
  repository text edited and deleted, who still owes the terms, consents
  not offered by default, consent given, withdrawn, given again with the
  history kept, the age configurable per country and never below 13. The
  existing signup, guest and Google tests send an agreement; nothing was
  weakened.
- **Walk (headless Edge, dev; API started with marketing consent offered)**:
  `/legal/terms` shows version 1 with the pending-review banner;
  `/legal/cookies` lists the real cookies; a guest booking without the age
  box is refused, with it is created and the guest record holds the
  acceptance; the signup form refuses unticked boxes and nothing is
  created, then records terms and notice (source signup, age 18) and no
  consent; Priya starts a draft from the repository text, saves it and
  publishes version 2 pending review — audited, and a PATCH of it is 409;
  Maya is shown the prompt with what changed, a new booking is refused
  `terms_required` while her privacy page still works, she accepts, both
  acceptances are kept and she is not asked again; she turns marketing
  email on and off under Your data (one record, withdrawal kept). 27/27
  checks. The walk's rows were removed from `petapp_dev` afterwards.

**Revised assumptions and departures from the plan:**

- **The text is stored in the database**, not a URL: what was accepted is
  provably the text that was shown, and a published row cannot change.
- **The cookie policy is published and versioned but never accepted**:
  everything it lists is strictly necessary (lawyer to confirm, question 4).
- **Age is a checkbox, not a date of birth**: nothing more is collected
  than the yes (data minimisation); the confirmed age is kept with the
  acceptance. The app does not know a person's country yet, so the
  per-country setting is ready but unused.
- **Corrections**: the publisher decides per version whether it is
  material; a correction must say what changed. Nothing asks again for it.
- **Sources** are `signup`, `google_signup`, `guest_booking`,
  `update_prompt` and `your_data`; the mobile apps will add theirs.
- **Professional agreements are drafts only**: no new document kind until
  the lawyer says they are needed (question 9).
- **The records are erased with the account (D18)**: the lawyer may want a
  minimal record kept for the limitation period instead.

1. **Objective.** Record what each person was told and agreed to, keeping
   **terms acceptance**, **privacy notice acknowledgement** and **consent**
   apart. Acknowledging the notice is **not** consent to processing.
2. **Scope.** G7, G14, D13, D16.
3. **Tasks.** Version legal documents; record acceptance and
   acknowledgement at signup, guest booking and Google sign-in, in the same
   transaction as the account; prompt existing users once when a version
   changes (terms: accept to continue; notice: shown and acknowledged);
   age confirmation (D16); consent records ready for future optional
   purposes (P17, P18), withdrawable as easily as given.
4. **Database** (change script; final names in the phase):

   | Table | Columns |
   |---|---|
   | `legal_documents` | id, kind (`terms` \| `privacy_notice`), version, publishedAt, url or text |
   | `terms_acceptances` | userId, documentId, version, acceptedAt, source (`signup_web`, `guest`, `google`, `reprompt`, `ios`, `android`) |
   | `notice_acknowledgements` | userId, documentId, version, shownAt, acknowledgedAt, source |
   | `consents` | userId, purpose (`marketing_email`, …), documentVersion, grantedAt, source, withdrawnAt, withdrawalSource |

   No IP stored with these (not needed to prove the record).
5. **API.** Current documents (public); acceptance and acknowledgement
   during signup; `GET/PUT /me/consents` (grant, withdraw); admin: publish
   a version (audited).
6. **Frontend.** Signup and guest checkboxes (terms, age), notice link;
   one-time update screen; Privacy notice and Cookies pages; "Your data"
   settings with consents.
7. **Security.** Only the person changes their consents; staff can view,
   not change; publishing is admin-only and audited.
8. **Tests.** Every account created has acceptance + acknowledgement rows;
   no signup without age confirmation; a new version prompts once; consent
   withdrawal recorded and honoured; no code treats acknowledgement as
   consent.
9. **Walk.** Sign up (web, guest, Google), publish a version, see the
   prompt, grant and withdraw a test consent.
10. **Acceptance.** As tested; the records are separate and complete.
11. **Dependencies.** Lawyer's draft notice and terms; D13, D16.

### Phase 3 — erasure, resumable and verified · L+ · ✅ done 2026-12-03

**What landed** (the plan as written follows this block):

- **Database** — `db/changes/010_erasure.sql`: `erasure_jobs` (one open job
  per person, enforced by a partial unique index) and `erasure_steps` (one
  row per step, with rows done, attempts and the last error); a new
  `users.status` value, `restricted_for_erasure`; and the G3 rewrite of
  existing audit summaries. `petapp.sql` updated; `verify.sh` identical.
- **The workflow** — `ErasureService` (request, cancel, staff) and
  `ErasureRunner` (the work):
  1. **Request**: the person confirms with their password, or, for an
     account without one, a sign-in within the last 10 minutes. The
     blockers (D2) are checked, and the last admin cannot delete itself.
  2. **Restrict at once**, in one transaction with the job: status
     `restricted_for_erasure`, every session ended, refresh tokens revoked.
     The account vanishes from search, profiles, listings and new bookings
     and visits (`AccountStatus.IsGone`).
  3. **The job**: 27 ordered steps (`ErasurePlan`). 24 are in Leash's
     database; then the Stripe customer, a **verification** step, and the
     confirmation email to the address captured at request time (dropped
     once sent).
  4. **Bounded batches**: each database step changes at most 1,000 rows per
     transaction and commits. Every batch first renews the job's lease, so
     a worker that has lost the job changes nothing.
  5. **Idempotent by predicate**: a step only touches rows that still hold
     the data, so a re-run finds nothing and a crash resumes where it
     stopped.
  6. **Retries** back off exponentially; after 8 attempts the job is
     `failed`. From the third attempt, and on a failed verification, the
     error is logged at Error, so it shows in the Errors tab.
  7. **External steps**: a Stripe or email outage leaves the job
     `pending_external`, never `completed`. A 404 from Stripe counts as
     already deleted. The email carries an idempotency key.
  8. **Verify**: every database step's predicate must match nothing, and
     the email must be gone from users, audit summaries, the person's
     activity rows, verification tokens and shelter profiles. If not, the
     job is `failed`, naming the locations, never the data.
  9. **Complete**: in the same transaction as the `user.erased` activity
     row.
- **What erasure does** — users scrubbed; pets and their health records
  deleted (a pet a vet appointment points at is kept as "A pet" with its
  notes emptied); messages become "Message deleted"; reviews written keep
  their stars without words; reviews about the person deleted; booking,
  visit and order notes blanked; adoption answers emptied, outcome kept;
  provider profiles emptied but kept, because bookings, visits and the
  business figures point at them; their rates, availability and listings
  deleted; notifications and tokens deleted; IP addresses cleared; audit
  staff notes about the person removed (the deletion's own reason is kept);
  activity lines that quoted typed words (a pet's name) rewritten to their
  wording without them (`LiteralFreeSummaries`).
- **When** (D1): "now" runs during the request. "In 7 days" emails a
  single-use cancel link (`/cancel-deletion#token=…`, expiring at the due
  time). `ErasureWorker` works due jobs every minute on every instance
  (claimed with `FOR UPDATE SKIP LOCKED`; `Erasure:Worker:*`).
- **API** — `GET /me/erasure` (blockers and how to confirm); `POST
  /me/erasure` (`{ password?, when }`; 202 with the job; 403 on a wrong
  password or a stale sign-in; 409 with `blockers`); `POST
  /auth/erasure/cancel` (anonymous, the emailed token). Admin: `DELETE
  /admin/users/{id}` runs the same pipeline with no window, refuses on
  blockers unless given a `reason` (audited with the blockers it overrode),
  and brings a scheduled job forward; `GET /admin/users/{id}/erasure`
  (support and up); `POST /admin/users/{id}/erasure/cancel` (admin,
  audited). The two public endpoints are rate-limited (10 an hour).
- **Frontend** — "Delete your account" (`/account/delete`, linked from the
  dashboard): what goes and what stays, the blockers with links, now or 7
  days, the password. A landing page that never says "deleted" unless it
  is, and the cancel page. In the console: blockers ask for a reason, a
  Deletion panel shows the job, and staff can cancel a scheduled one.
- **G3** — audit summaries name accounts by id; existing rows rewritten
  (including the background-check and subscription summaries, resolved
  through the target's owner).
- **The map** — profiles `Scrub`; `reviews.toUserId` `Delete`; the activity
  metadata declared to hold no typed words; the `erasure_jobs` and
  `erasure_steps` rules; D1, D2 and D4–D6 closed. `docs/personal-data.md`
  regenerated.
- **Tests** (+30, `ErasureTests.cs`):
  - The **everything account**: one person who is an owner, caretaker, vet,
    shelter and applicant, with a row in every location. It is erased, then
    asserted table by table, along with the other parties' views.
  - Resume after a worker dies mid-step, and a lost lease that changes
    nothing.
  - Every step run twice finds nothing to do.
  - A Stripe outage and a mail outage stay `pending_external` until
    recovery.
  - Verification catches steps marked done that never ran.
  - **70,000 activity rows** erased in bounded batches.
  - The blockers, re-authentication, the window and cancel (single use, too
    late), and the admin override and its audit row.
  - G3, and the migration rewriting old rows.
  - Over HTTP: the status codes, the cookie, the 409's blockers and the
    console.
  - Plan coverage: every rule that erasure changes has a step, every step
    covers real locations, every step has SQL, and every activity line that
    quotes typed words has a version without them.
- **Walk** — headless Edge over the DevTools protocol, on `petapp_dev`:
  1. Maya (bookings and visits under way) sees "Finish these first" with
     links, and no delete button.
  2. A new account deletes in 7 days. It is signed out, restricted, cannot
     sign in and has no public profile. The emailed link cancels it, the
     token is wiped from the address bar, and it signs in again.
  3. A wrong password changes nothing; "now" deletes, and the row is
     scrubbed.
  4. The caretaker still opens the booking, without the person's name or
     notes.
  5. An admin deletes an account with a paid order: the confirm, then the
     reason prompt. The Deletion panel shows 27 of 27 steps done, and the
     audit row names the account by id and keeps the reason.

  The walk's rows were removed afterwards.

**Revised assumptions and departures from the plan:**

- **Cancel is the emailed link, not `DELETE /me/erasure`**: the account is
  signed out and restricted at once, so it cannot call an authenticated
  endpoint. The link is the credential, as for a password reset. For the
  same reason there is no signed-in status page; the landing page and the
  emails say where it stands.
- **No `lastKey`**: each step's predicate only matches rows that still hold
  the data, so progress is the data itself. A key would add state without
  adding safety.
- **External steps run in the job, not a separate outbox table**: they are
  the last steps of a durable, leased, retried job, which is what the
  outbox would have been.
- **Profiles and appointment-linked pets are scrubbed, not deleted**:
  deleting them would cascade into the other party's appointments and
  bookings, and break the business figures.
- **"An admin task" on repeated failure** is the Errors tab entry; there is
  no task list in the app.
- **The DSAR path** (support acting on a verified request) uses the admin
  endpoint today; Phase 4 adds the request record it should cite.
- D3, B1, U6 and U7 are built on the recommended answers above and stay
  open for the accountant and the lawyer.

1. **Objective.** Erase a person's data everywhere the map says, safely for
   large histories, without ever reporting success that did not happen.
2. **Scope.** G1, G2, G3; C3 rules; Stripe customer; admin and
   self-service paths.
3. **Tasks** — the workflow:
   1. **Receive and validate** the request (self-service, admin, or
      support on a verified DSAR).
   2. **Authenticate**: password or a sign-in within the last 10 minutes
      (self-service); identity verified in the DSAR record (support).
   3. **Restrict at once**: sessions revoked, account status
      `restricted_for_erasure`, hidden from search, profile and listings
      withdrawn, no new bookings — in one short transaction.
   4. **Create a durable `erasure_jobs` row** with the planned steps
      (one per map rule), `dueAt` (D1), and status `scheduled`.
   5. **Process in bounded batches**: each step updates at most N rows per
      transaction (by index, e.g. 1,000), records its progress, and commits.
      No single transaction spans the whole history.
   6. **Track progress** per step: rows done, last key, attempts, error.
   7. **Retry safely**: every step is **idempotent** — it only changes rows
      that still hold the data (`WHERE body <> 'Message deleted'`), so a
      re-run after a crash continues where it stopped. Backoff on failure.
   8. **External operations through an outbox** (Stripe customer deletion
      when D3 allows, confirmation email to the address captured at request
      time and dropped after sending), each idempotent with a provider key.
   9. **Verify**: a final step queries every map location for the person's
      id, email and name and fails if anything the rules say must go is
      still there.
   10. **Mark complete only after verification and all external steps
       succeed.** A provider outage leaves the job `pending_external`; the
       person sees "Your data in Leash is erased; removal from our payment
       provider is in progress", never "complete". Repeated failure raises
       an error in the Errors tab and an admin task.
   Rewrite audit summaries without emails (G3) — new rows and existing
   ones. Admin deletion uses the same pipeline with no window.
4. **Database.** `erasure_jobs` (id, userId, requestedBy, source, requestedAt,
   dueAt, status, completedAt) and `erasure_steps` (jobId, rule, status,
   rowsDone, lastKey, attempts, lastError); new `users.status` values; a
   one-off rewrite of existing audit summaries.
5. **API.** `POST /me/erasure` (with D2 blockers as 409 with a list),
   `DELETE /me/erasure` (cancel within the window), `GET /me/erasure`
   (status); admin endpoints reuse the job.
6. **Frontend.** "Delete my account" in "Your data": blockers, choice of
   now or 7 days, password, status page; admin: job status per user.
7. **Security.** Rate-limited; re-authentication; staff override needs the
   admin role and a reason, audited; jobs never log the data they erase.
8. **Tests.** The **everything account**: seed one person with a row in
   every map location, erase, and assert each rule (deleted, blanked,
   pseudonymized, retained) table by table; **kill mid-job and resume**; run
   every step twice (idempotency); Stripe outage keeps `pending_external`
   and never `complete`; other parties' records stay correct (booking
   still on the caretaker's list, thread readable, ratings average right).
9. **Walk.** As an owner with bookings, messages and a review: blocked
   deletion, clear the blocker, delete with a window, cancel, delete now;
   the caretaker's and vet's views afterwards; admin sees the job.
10. **Acceptance.** Verification step passes on the everything account at
    load-test scale (a user with 70k activity rows) in bounded batches;
    no false "complete".
11. **Dependencies.** Phase 0; D1–D6; B1 for vets and shelters; U6, U7.

### Phase 4 — privacy rights workflow · L · ✅ done 2026-12-04

**What landed** (the plan as written follows this block):

- **Database** — `db/changes/011_privacy_requests.sql`:
  - `privacy_requests`, the register: every request, whatever the channel,
    with its type, identity status, due date, extension, assignee, status,
    outcome and download window. No foreign key onto `users`, like the
    logs: the record outlives the account.
  - `users` gains `pendingEmail`, `restrictedAt` and `objectedTo`.
  - `petapp.sql` updated; `verify.sh` identical.
- **The copy and the portable file** — `ExportPlan` and `ExportDocument`:
  - 33 sections say which rows are the person's, in each capacity (the
    bookings they made, the bookings they took as a caretaker…). The
    columns come from the map's `Export` rule; credentials never.
  - **Art. 15(4)**: rows about the person written by someone else return
    only the person's part (`Only`). A booking they took says when and
    what, not the owner's note; a review of them keeps the stars and
    words, not who wrote it. Activity lines read "Another person
    accepted your booking", never a name.
  - **Access**: HTML (self-contained, loads nothing) and JSON, each
    section with its purposes, legal basis, recipients and retention,
    and an `elsewhere` list (backups, email, logs, Stripe, Google).
  - **Portability**: JSON of `AccessAndPortability` columns, only in
    sections the person provided.
  - Read in one repeatable-read snapshot. `ExportPlanCoverageTests` fails
    the build if the map exports a column no section returns.
- **Self-service** — `PrivacyService`, `PrivacyController`, the "Your data"
  page (`/account/data`, linked from the dashboard):
  - Access and portability: the password (or a sign-in in the last 10
    minutes) and the download is ready at once, for 7 days. Asking again
    replaces the previous link. Each download is in the activity log.
  - Rectification, restriction and objection go to the register, one
    open request of a kind at a time; the person can withdraw one.
  - **Email change (G12)**: re-authentication; the new address is held
    as pending until the link sent to it is used (24 hours, a newer
    request replaces it); the old address is then told, without the new
    one. `/confirm-email` works signed out.
- **The register** — staff role **`privacy`** (admin holds it), the
  "Privacy" tab:
  - Open requests first, the most overdue at the top, with open and
    overdue counts. Staff record requests that came by email, phone, post
    or in person; the clock runs from receipt.
  - Actions: verify identity (or mark it failed), take it, **extend once
    with a reason** (to three months from receipt; the person is
    emailed), complete, refuse with a reason (emailed, with the right to
    complain), lift a restriction.
  - **Completing** needs a verified identity, then does the right:
    - access and portability: the download appears in the person's
      account;
    - erasure: runs the Phase 3 job; blockers come back until staff give
      a reason, which goes to the `user.delete` audit row as "Privacy
      request {id}: …";
    - restriction: sets `restrictedAt`;
    - objection: upholds it for one of P11–P14;
    - rectification: records what was corrected.
  - Staff can download a person's data to send it themselves.
  - Every view, action and download is audited (`privacy.*`).
- **Restriction and objection have an effect** — the admin leaderboards
  (P14) leave out a restricted person and anyone whose objection to P14
  was upheld; the totals are unchanged.
- **Erasure** — a new step empties `privacy_requests.contactEmail` and
  `details`, matched by account or by the person's address; the record of
  what was asked stays (D15). The account step clears `pendingEmail`, and
  verification also searches `privacy_requests`.
- **Map** — `privacy_requests` and the three `users` columns; the
  "exports" location is now "not stored". `docs/personal-data.md`
  regenerated.
- **Tests** (+28):
  - `PrivacyTests` on the everything account: every section it has rows
    in, each row exactly the map's columns. No password hash, token,
    other person's name, address, IP or private note. Portability only
    provided columns. The HTML loads nothing.
  - Re-authentication, the 7-day window, a new download replacing the
    old, someone else's download not found.
  - The register: order and counts, the due date from receipt, one
    extension with a reason, identity before completion, each right's
    effect, an erasure request through the job and its blockers, the
    role and the audit of every view.
  - Email change: the link, the replaced link, cancel, an address taken
    meanwhile, the old address told.
  - Over HTTP: 201/202/403/404/409/410, `Cache-Control: no-store`, the
    attachment, the register's 403.
  - `ExportPlanCoverageTests` (3); the leaderboard exclusion; the erasure
    test now covers privacy requests and `pendingEmail`.
- **Walk** — headless Edge, on `petapp_dev`:
  1. A new account downloads its copy from "Your data": the page has its
     pet and name and loads nothing; the JSON downloads again from the
     list.
  2. It asks for a correction: open in the register.
  3. It changes its email: the old address stays until the link is
     used; the link uses the fragment, which is wiped; the new address
     works.
  4. Priya (admin) opens the Privacy tab: the open count, the request
     (audited), completes it with what was corrected.
  5. She records a restriction that came by email, verifies, completes:
     the account is restricted; she lifts it.
  6. The person signs in with the new address and sees both answers.

  The walk's rows were removed afterwards.

**Revised assumptions and departures from the plan:**

- **No `privacy_exports` table, and no files**: the copy is built from
  the database each time it is downloaded and never stored. A stored copy
  of everything about a person is the most valuable thing to steal, and
  nothing needs it. "Encrypted at rest, 7-day expiry, one link per
  person" becomes: nothing at rest, a 7-day window on the request, and a
  new request closing the previous one.
- **`refusalOrExtensionReason` and `notes` are `extensionReason` and
  `outcome`**: the outcome is what the person is told, whether the
  answer is yes or no.
- **Routes**: `GET /me/privacy` (the page), `POST /me/privacy-requests`,
  `POST /me/privacy-requests/{id}/withdraw`,
  `GET /me/privacy-requests/{id}/download?format=json|html`,
  `POST /me/email` + `DELETE /me/email/pending` + `POST /auth/email/confirm`
  (anonymous: the link may be opened on another device), and
  `/admin/privacy-requests` (list, record, view, act, export).
- **Restriction "freezes the data under dispute"** is done by staff not
  changing it while the request is open; the app-wide effect today is the
  P14 leaderboards, the only processing not needed to serve the person
  that reads people one by one. P11–P13 (security, errors, the activity
  log) are needed to run the service and keep it safe; an objection to
  them is recorded, and staff weigh it case by case (Art. 21(1)).
- **Identity** for self-service is the signed-in session plus
  re-authentication for a download or an email change; for other
  channels staff record it. The lawyer's identity-check rules are open.
- The Art. 15(4) limits (`Only` per section) are the recommended answer
  and stay open for the lawyer.

1. **Objective.** Handle every data-subject right through one tracked
   workflow, with self-service where safe.
2. **Scope.** Art. 15 (access), 16 (rectification), 17 (erasure — via
   Phase 3), 18 (restriction), 20 (portability), 21 (objection); G4, G12.
3. **Tasks.**
   - **DSAR register**: every request, whatever the channel.
   - **Access package**: all personal data per the map's `Export`, plus the
     purposes, recipients, retention and source (B2) — HTML + JSON.
   - **Portability file**: only `AccessAndPortability` data, JSON.
   - **Rectification**: self-service for profile, pets and address (exists);
     **verified email change** (confirm the new address, notify the old);
     anything else (another party's record about them) through the register
     with staff review.
   - **Restriction**: an account flag that stops non-essential processing
     and freezes the data under dispute while a request is reviewed.
   - **Objection**: to legitimate-interest processing (P11–P14) reviewed
     case by case; outcome recorded.
4. **Database.** `privacy_requests`: id, userId (or contact if no account),
   type (`access`, `portability`, `rectification`, `erasure`, `restriction`,
   `objection`), channel, receivedAt, identityStatus (`unverified`,
   `verified`, `failed`), dueAt (receivedAt + 1 month; extendable by 2
   months with reason), assignedTo, status, respondedAt, outcome,
   refusalOrExtensionReason, notes. `privacy_exports` (requestId, file,
   expiresAt). Email-change tokens reuse `verification_tokens`.
5. **API.** `POST /me/privacy-requests` (access, portability, restriction,
   objection), `GET /me/privacy-requests`, `GET /me/exports/{id}` (owner
   only, expiring); `PATCH /me/email` (two-step); staff endpoints for the
   register.
6. **Frontend.** "Your data": request access or portability, download,
   change email, ask to restrict or object; admin: the register with
   deadlines, overdue first.
7. **Security.** Access to the register: a dedicated staff permission
   (proposed `privacy`, beside the existing roles); every staff view and
   download of a request or export audited; exports encrypted at rest,
   7-day expiry, one download link per person.
8. **Tests.** Access package contains every `Export` field of the
   everything account and **nothing private of other people** (other
   party's email, IP, private notes); portability contains only provided
   data; due dates and extensions computed; email change requires both
   confirmations; restriction blocks the processing it should.
9. **Walk.** Each request type from a customer; staff handle them through
   the register; an overdue request shows first.
10. **Acceptance.** Every right has a path; deadlines tracked; exports
    correct and isolated.
11. **Dependencies.** Phase 0; Phase 3 (restriction state, erasure);
    lawyer on 15(4) limits and identity checks.

### Phase 5 — retention, minimization, backups and deletion tombstones · M–L · ✅ done 2026-12-05

**What landed** (the plan as written follows this block):

- **Database** — `db/changes/012_retention.sql`:
  - `retention_runs`: one row per run, with each rule's count; the error
    column holds rule names and error types only.
  - `users."inactivityWarnedAt"` (D8).
  - Indexes for the cut-offs: notifications, refresh and verification
    tokens, webhook events.
  - **D17**: stored owner coordinates rounded to 2 decimals (about 1 km);
    `UserRepository` rounds on every create and update (`Coordinates.Round`).
  - `petapp.sql` updated; `verify.sh` identical.
- **The retention job** — `PrivacyRetention`, run by `PrivacyRetentionWorker`
  every 6 hours (`Privacy:Retention:IntervalMinutes`), a minute after start:
  - One advisory lock, so two instances never run it at once; the second
    records nothing and skips.
  - Batches of 5,000 rows. One rule failing does not stop the others; the
    run is marked failed with the rule's name.
  - 16 rules (`RetentionRules.All`), each with the decision that set it:
    - activity log: security events (the whole `auth` category) at 12
      months, IP cleared at 90 days, everything else at 24 months — whole
      month partitions dropped, then the remaining rows trimmed;
    - the staff audit log and finished erasure jobs at 6 years;
      answered privacy requests 3 years after the answer (D15);
    - refresh tokens 7 days after expiry, verification tokens at expiry,
      notifications at 12 months with any queued email (D10);
    - adoption answers 6 months after the decision, blanked exactly as
      the erasure step blanks them (D6);
    - webhook payloads at 30 days, whatever their status (G16);
    - **guest accounts (D9)**: never claimed, created and with their last
      booking or visit ended more than 90 days ago — through the Phase 3
      erasure job;
    - **inactive accounts (D8)**: last seen (sign-in or app token) 3
      years ago → a warning email, then `inactivityWarnedAt`; still unused
      30 days later → the erasure job. A sign-in after the warning starts
      the clock again. An account with D2 blockers is not warned;
    - the deleted-accounts register and the job's own run history.
  - At most 200 accounts per rule per run go to the erasure job, so a
    backlog drains over several runs.
  - Every period is a setting (`Privacy:Retention:*`), clamped so a typo
    cannot empty a table.
  - The run is logged with rule names and counts, never a person.
- **The deleted-accounts register** — `IDeletionRegister`, a database of its
  own (`ConnectionStrings:Register`, schema in `db/register.sql`):
  - One row per erased account: id, when, the job, and the payment
    provider's reference only until the provider step has run. No email or
    name.
  - Written by a new **first** erasure step, `deletion-register`, before
    anything is erased; it retries like the database steps.
  - Expires at the backup window (35 days) + 30 days. An id tied to
    finance records Leash keeps (D3) stays, reduced to the id and date.
  - The API refuses to start without one outside Development, unless
    `Privacy:Register:Provider=none` says so deliberately; it refuses one
    that points at the main database.
- **The restore gate** — `RestoreGate`, checked by `RestoreGateCheck`
  before the API accepts traffic:
  - An id in the register whose account is back (not erased, no open
    erasure job) means a backup was restored. The API **refuses to start**
    and says to run `dotnet Leash.Api.dll --reconcile-restore`.
  - The reconcile replays the Phase 3 erasure for each one (source
    `restore`, no email) and reports what is still back.
  - Runbook: "Restoring a backup" in `deploy/README.md`.
- **Erasure** — two new sources, `retention` and `restore`
  (`EraseBySystemAsync`), re-checked under the row lock. Retention honours
  the D2 blockers; restore does not wait. The confirmation email for an
  inactive account says it had not been used for 3 years.
- **Admin** — `GET /api/v1/admin/retention` (staff role `privacy`) and the
  **Retention** tab: the last run and what each rule changed, earlier runs,
  the register's size, and an alert if erased accounts are back.
- **Map and decisions** — retention texts updated, `inactivityWarnedAt`,
  `retention_runs`, and the register as an external location.
  `docs/personal-data.md` regenerated. D7–D10, D14 and D17 closed in
  `Decisions.cs`.
- **Tests** (+18 new, -2 removed: 1490 passing, ~20 min):
  - `RetentionTests`: every rule on both sides of its cut-off, a rerun
    changing nothing, the lock, partition drops, guests, the inactive
    warning and erasure (staff, blocked and recently active accounts left
    alone), the register written first and expiring, the gate finding
    and reconciling, the register settings, coordinates.
  - `RetentionEndpointTests`: the privacy role sees it; an owner gets 403.
  - **`RestoreDrillTests`**: the drill with the real tools — `pg_dump`,
    erase the account, `pg_restore` into a scratch database, the API
    refuses to start, the reconcile erases it again, the API starts.
  - The two tests of the fulfilment job's webhook purge are gone with
    the purge.
  - The suite's register reset is a `DELETE`, not a `TRUNCATE`: a
    truncate makes a new file and an fsync on each of ~1,500 resets, and
    the first full run took 50 minutes (one start-up timed out).
- **Walk (headless Edge, dev)**: Priya opens Admin → Retention — the 16
  rules with their periods and decisions, the register configured, no
  erased account back; the job's first run starts a minute after the API
  and shows Completed; Maya (owner) gets 403 and the "Staff only" page.
  The staging restore drill waits on U1.

**Revised assumptions and departures from the plan:**

- **No `restore_state` marker**: the gate compares the database with the
  register at every start. A marker can be restored along with the
  database; the comparison cannot be fooled by that.
- **The API creates the register table** at start (`db/register.sql` is a
  copy), so a server needs only the empty database.
- **Webhook payloads are deleted at 30 days whatever their status**: an
  event still failing after 30 days is past Stripe's retry window.
- **Staff accounts are never warned or erased for inactivity**; their
  access is removed by an admin.
- **"Last seen" includes app sign-in tokens**, not only web sign-ins, so a
  mobile user who never signs in again on the web is not inactive.
- **Finished erasure jobs are kept 6 years**, like the audit log they
  explain.
- **Finance records' personal fields per country (D3)** are not built:
  D3 is still open with the accountant. Orders and payments are kept.
- **Exports at 7 days** needs no rule: Phase 4 stores no export.
- **Backup isolation and the staging drill wait on U1**: there is no
  production host or backup system yet. The drill in the test suite is
  the same steps against a local server.

1. **Objective.** Keep nothing longer than its period, and make sure a
   restored backup can never bring an erased person back.
2. **Scope.** B6, D6–D10, D14, D17; G8, G9, G10, G16, G17.
3. **Tasks.**
   - **`PrivacyRetention` job** (advisory lock, batches of 5,000, every 6
     hours, idempotent), one rule per row of B6 and D6–D10: security
     activity at 12 months, general activity at 24 months (drop month
     partitions), activity IP at 90 days, refresh tokens 7 days after
     expiry, verification tokens at expiry, notifications at 12 months,
     adoption answers at 6 months after decision, guest accounts (D9) and
     inactive accounts (D8, after warning) through the Phase 3 pipeline,
     exports at 7 days, webhook payloads at 30 days, finance records' personal
     fields after D3.
   - **Minimization**: owner coordinates rounded (D17).
   - **Deletion register (tombstones)**: one row per erased account —
     `userId`, `erasedAt`, `jobId`, and, only while an external step is
     pending, the provider reference it needs (e.g. Stripe customer id). **No
     email, name or other personal data.** It lives **outside the main
     database** (a separate small database or an append-only object store
     with its own backups), so restoring the main database to an older point
     cannot also roll back the register.
   - **Restore gate**: a restored database starts in maintenance mode; a
     command compares its users with the register, **replays the Phase 3
     erasure** for every listed id that is back, and only then lets the API
     accept traffic (the API refuses to start while a restore is
     unreconciled).
   - **Tombstone protection and expiry**: written by the erasure job only;
     readable by the restore gate and admins; kept for the **backup window
     (D14) plus 30 days**, then deleted — except an id linked to retained
     financial records, kept id-only until those records expire.
   - **Backup isolation**: encrypted, in the EU/EEA, separate credentials,
     not reachable from the application, expiring per D14.
4. **Database.** Partition-drop retention for activity; the register's own
   store; a `restore_state` marker.
5. **API.** None public; admin view of retention runs and the register size.
6. **Frontend.** Admin: last retention run and counts.
7. **Security.** Register write path limited to the erasure job; restore
   gate requires an operator; all runs logged without personal data.
8. **Tests.** Each retention rule with rows on both sides of its cut-off;
   reruns change nothing; the job's run time measured on a load database;
   **restore drill test**: back up, erase an account, restore the backup to
   a scratch database, run the gate, assert the account is erased again
   and the API refused traffic until then.
9. **Walk.** A real restore on staging following the runbook.
10. **Acceptance.** Retention runs bounded and idempotent; an erased
    account cannot reappear after any restore within the backup window.
11. **Dependencies.** Phase 3; U1 (backup system, point-in-time recovery);
    D6–D10, D14, B6 approved.

### Phase 6 — security, transfers and breach readiness · M · ✅ built 2026-12-05 — the drill and the owner's answers pending

**What landed** (the plan as written follows this block):

- **Database** — `db/changes/014_staff_access.sql`: `staff_access_log` —
  who (`actorUserId`), which screen (`what`), every account the screen
  showed (`subjectUserIds`, GIN-indexed), the record opened (`targetId`),
  the filters used (`filters`: enum values and ids; a search box or an IP
  filter is `true`, never its text), how many rows, when. **Append-only**:
  a trigger refuses every `UPDATE` and any `DELETE` of a row younger than 6
  years. No foreign key — the record outlives anything that happens to an
  account. `petapp.sql` updated; `verify.sh` identical; applied to
  `petapp_dev`.
- **Decided in the phase: a table of its own, not `admin_audit_log` rows.**
  Volume: a read is written on every admin page view, several per page
  (the user page writes up to four), against a handful of audit rows a day;
  every audit row is also mirrored into the activity log; and erasure
  rewrites audit rows, whereas an access record is never rewritten.
- **API** — `IStaffAccessLog.RecordAsync`, called once by each read after
  its role check passes and before it answers; a refused or not-found read
  records nothing, and a record that cannot be written fails the read.
  Seventeen screens (`StaffAccessKinds`): a person's page, their deletion
  status, their terms and consents; the user search; professionals;
  payments; memberships; the privacy register, a request and its download;
  who has not accepted the terms; the activity log, the request log, an
  error's events, the business leaderboards; and, outside the console,
  store operations opening someone else's order and the fulfilment queue.
  The privacy view and download keep their Phase 4 audit rows too.
  `GET /api/v1/admin/access-log?subjectUserId=|actorUserId=|what=` (admin;
  reading it is not itself recorded).
- **Retention** — rule `staff-access`, 6 years (B6), deleted by the
  retention job (`Privacy:Retention:StaffAccessYears`, not below 6: the
  trigger's floor).
- **Map** — `staff_access_log` (P13, kept at erasure: the ids then point at
  the scrubbed account; not exported — lawyer question 13); the
  `staff-exports` and IIS-log notes updated; `docs/personal-data.md`
  regenerated.
- **Frontend** — on the admin user page, admins see **"Who opened this
  person's data"**, and for a staff account **"What this staff member
  opened"**, with Show more. The adoption form says the children field is a
  number only and asks applicants not to name the people they live with
  (D16).
- **Documents**:
  - `docs/processors.md` — the processor and transfer register (B5): what
    the code sends to the host, Resend, Stripe (server and Stripe.js),
    Google, Cloudflare's quick tunnel and the team; each with role,
    region, subprocessors, DPA, transfer mechanism and TIA, most **[open]**.
  - `docs/breach-runbook.md` — contacts to fill in; the Art. 33/34 clock;
    contain, investigate (with the SQL over the access records), assess,
    notify, tell, close; risk assessment and register templates; a message
    to people; a tabletop scenario with target times.
  - `docs/staff-data-policy.md` — named accounts, least role, no data out
    of the console, direct database access as the exception, what is
    recorded, reporting; a confirmation to sign (U9).
  - `deploy/README.md` — §6 EU hosting checklist (region, backups, DPAs,
    HTTPS and HSTS, secrets, PostgreSQL closed to the internet, named
    accounts); §7 server logs (IIS: no query string, 30 days by scheduled
    task; PostgreSQL log settings; `cloudflared`) for U8; the `014` notes.
  - `ARCHITECTURE.md` §2 Step 1b — the privacy-by-design checklist (nine
    questions, where each answer goes, which test enforces it) and the rule
    that a staff screen records the look.
  - `docs/legal/lawyer-review-checklist.md` — questions 13–16: access
    records (retention; Art. 15 content, *Pankki S* C-579/21), recording
    staff (notice, employee representation), breach notification (the
    authority, the template), a second factor for staff.
  - `docs/legal/privacy-notice.md` — the staff access records in the
    retention table and §12; §5 points to the register (D002 regenerated).
  - `docs/dpia-screening.md` — §4.3 and the controls table brought up to
    date (Phases 3, 5, 6 done).
- **Tests** — `StaffAccessTests` (+31): each read writes exactly one
  record (a Theory over eleven screens), a list records every account it
  showed and its row count, a privacy request's view and download, the
  deletion status, store operations opening an order (and the owner
  opening theirs does not), a search box's text not kept, refused and
  not-found reads record nothing, the records by subject and by actor and
  their cursor, admin-only (403 for support, ops and a customer; 401
  signed out), the database refusing an update and an early delete, the
  retention job at 6 years, and records surviving the person's erasure.
  Full suite 1557 passing (21 min); build, lint and `verify.sh` clean.
- **Walk (headless Edge, `petapp_dev`, production build)** — 17 checks:
  Tom (support + finance) opens Maya's page and the payments; one record
  each, none for the panels he cannot see; he gets 403 on the records and
  sees no panel. Priya (admin) sees "Tom Okafor · Account page" on Maya's
  page and Tom's looks on his; the API filters by staff member and screen;
  her own looks are recorded and reading the records is not; no sideways
  scroll at 390 px. Maya sees the adoption form's new hints. Against the
  dev server every view recorded twice: React's StrictMode runs effects
  twice in development, so two requests really were made — a production
  build makes one. The walk's records were removed afterwards.
- **Not done — needs people:**
  - **The tabletop drill** (`docs/breach-runbook.md` §8) — with the client.
  - **The owner's answers**: U1 (host), U2 (Resend region), U3 (Stripe
    entity), U5 (where the team works from), U8 (log settings on the real
    host), U9 (who holds database credentials; data kept outside the app);
    the names in the runbook's §0.
  - **The lawyer**: every row of the register, the runbook, questions
    13–16.

**Revised assumptions and departures from the plan:**

- **Access records are their own table** (task 4's choice), for the
  reasons above.
- **Every screen that shows people is recorded, not only the five the plan
  named** (person page, payments, memberships, privacy request, export):
  lists and searches showed the same people, and monitoring shows user ids
  and IPs. Lists record the accounts on the page they returned.
- **The search text is not kept** — only that a search box was used and
  which accounts it returned. Keeping it would put names and emails typed
  by staff into a 6-year log that erasure does not rewrite.
- **Reading the access records is not recorded**: they show staff activity,
  and the people in them only by id.
- **The breach register and the drill record live outside the repository**
  — they are incident records, not code. The runbook holds the templates.
- **Monitoring of staff** is itself processing of staff data; the policy
  tells them, and lawyer question 14 asks what more is needed.
- **G22 (the background-check note)** is not changed: it waits on U4, as
  the plan said.
- **No second factor for staff** was built; it is lawyer question 16.

1. **Objective.** Document and control who processes data where, audit
   staff access to personal data, and be ready for a breach.
2. **Scope.** B5, G13, G18, G19, U1–U5, U8, U9.
3. **Tasks.**
   - **Processor and transfer register** (`docs/processors.md`): B5
     completed — purpose, data, region, subprocessors, remote-access
     locations, DPA status, transfer mechanism, TIA where needed.
   - **EU hosting checklist** in `deploy/README.md`: database, API, backups,
     logs in the EEA; TLS and HSTS; secrets in environment variables;
     PostgreSQL not reachable from the internet; staff access by named
     accounts only.
   - **Staff read auditing**: opening a person's admin page, payments,
     memberships, a privacy request or an export writes an access record
     (who, whose, what, when) — kept per B6 administrative actions.
   - **Breach procedure** (`docs/breach-runbook.md`): detect, contain,
     assess risk, decide. **Notify the supervisory authority within 72
     hours of becoming aware, unless the breach is unlikely to result in a
     risk** to people (Art. 33); **tell the people affected without undue
     delay when the risk is high** (Art. 34), unless an exception applies.
     A **breach register** records every breach, including those not
     notified (Art. 33(5)). The request, audit and error logs answer "who
     saw what, when".
   - **Breach risk assessment template**: data types, volume, people, ease
     of identification, consequences, mitigation.
   - **Children**: forms state the service is for adults (D16); adoption
     forms collect children's **counts** only and say not to name them.
   - **Privacy by design**: a checklist in ARCHITECTURE for every new
     column, integration and feature (map rule, purpose, basis, retention,
     export, erasure, processor).
4. **Database.** Access-record table or entries in `admin_audit_log`
   (decided in the phase; volume measured first).
5. **API.** Access records written by the admin read endpoints.
6. **Frontend.** Admin: who viewed a person's data (admin role only).
7. **Security.** Access records are append-only for staff.
8. **Tests.** Each audited read writes one record; non-admins cannot read
   the records.
9. **Walk / drill.** A **tabletop breach exercise** with the client using
   the runbook; timings recorded.
10. **Acceptance.** Every processor documented with DPA and transfer basis
    (or marked pending with an owner); staff reads audited; drill done.
11. **Dependencies.** U1–U5, U8, U9; lawyer for transfers, DPIA outcome,
    notification thresholds and the authority to notify.

### Phase 7 — walk, load test and sign-off · S–M · ✅ built 2026-12-06 — sign-off not met

**What landed** (one commit on `gdpr`; the report is `docs/gdpr-signoff.md`):

- **The authorization walk** as a test, `GdprAuthorizationWalkTests`: nine
  callers × every GDPR endpoint (19 staff, 12 self-service, 5 public); a
  guard that fails when a GDPR route is added without joining the walk; one
  person's request "not found" through everyone else's routes.
- **The browser walk**: the same nine callers at 1280 and 390 px on a
  production build, 144 screen visits, 854 checks, none failed.
- **The load run** on a 1.8 GB scratch database with three very large
  histories (one owner with ~375,000 rows). Every copy complete, every
  erasure verified. Three fixes: the erasure batch on the partitioned logs
  probes by primary key instead of reading the whole log per batch;
  "this person's profile" compared with `=` (the `IN` form read whole tables
  inside an `OR`); `db/changes/015` indexes `messages."fromUserId"` and
  `reviews."fromUserId"`. Known costs recorded, not changed: "delete now"
  for the largest account takes 15–30 s in the request; the largest JSON copy
  is 141 MB, built in memory.
- **Not done here:** the restore drill on staging (U1) and the breach
  tabletop drill; handing the documents to the lawyer is the client's step —
  `docs/gdpr-signoff.md` §5 is the pack.


1. **Objective.** Prove the whole system end to end before production.
2. **Scope.** Every new screen and job.
3. **Tasks.** Walk as owner, guest, caretaker, vet, shelter, support,
   finance, privacy staff and admin at 1280 and 390 px; erasure and export
   on a load database (users with large histories); restore drill (Phase
   5) on staging; update STATUS, HANDOFF, ARCHITECTURE; hand the lawyer
   `docs/personal-data.md`, `docs/processors.md`, the retention table, the
   DPIA screening and the breach runbook.
4. **Database.** None.
5. **API.** None.
6. **Frontend.** None.
7. **Security.** Re-run the authorization walk for every new endpoint.
8. **Tests.** Full suite; build; lint; `verify.sh`.
9. **Walk.** As above.
10. **Acceptance.** Part F all true; every Part B decision resolved.
11. **Dependencies.** Phases 0–6; signed decisions.

---

## Part E — rules for building it

- **The map is the single source.** Export, erasure, retention and the
  records-of-processing document all read `PersonalDataMap`; no
  table-specific privacy code outside it.
- **Privacy by design for every change.** A new column, integration, file
  store or feature adds its map rule (purpose, basis, retention, export,
  erasure, processor) in the same commit; the coverage tests enforce what
  they can, review the rest.
- **Erasure is restrict first, then bounded, idempotent batches;** external
  calls only through the outbox; completion only after verification.
- **Never hard-delete records other people rely on;** pseudonymize the
  erased person and remove their own free text (C1).
- **Free text is never assumed anonymous.**
- **Logs never gain personal data to make privacy work**: jobs record ids
  and counts, not contents; the deletion register holds no email or name.
- **Every retention rule is time-bounded, indexed, batched, idempotent,
  advisory-locked and measured on a load database.**
- **Exports show the requester's data only;** other people appear by
  display name, never by contact details or private notes.
- **Consent is never inferred** from terms acceptance or notice
  acknowledgement.
- **All repository rules still hold**: authorization in the API on every
  request, one error envelope, one transaction per multi-row write, change
  scripts with `verify.sh`, tests first, commit as rehman427 with no
  trailer, never push.

---

## Part F — acceptance checklist

Production sign-off requires every line true. Status on 2026-12-06, with the
evidence and who must act on each open line: `docs/gdpr-signoff.md`.

- [x] Every database column is classified in `PersonalDataMap`; an unclassified column fails the build. *(Phase 0)*
- [ ] Every external store, log, backup and processor is in the map, and every configured integration has an entry.
- [ ] Every processing purpose has a recorded legal basis, approved by the lawyer.
- [x] Terms acceptance, privacy-notice acknowledgement and consent are separate records; consent can be withdrawn as easily as given. *(Phase 2; the documents themselves await the lawyer)*
- [x] No public page contacts a third-party host except Stripe on checkout; user-supplied image links cannot reach foreign hosts. *(Phase 1)*
- [x] Development mail logging cannot run in production and never logs links. *(Phase 1)*
- [x] The access package contains all of the person's data and nothing private about anyone else; portability contains only provided data. *(Phase 4; the Art. 15(4) limits await the lawyer)*
- [x] Erasure covers every applicable location, survives interruption, is idempotent, and is reported complete only after verification and external steps. *(Phase 3)*
- [x] Shared records stay correct for the other party, with the erased person pseudonymized and their free text removed. *(Phase 3)*
- [x] Audit and activity logs keep no email or name of an erased person. *(Phase 3; names are resolved when read, emails and typed words rewritten)*
- [ ] A restored backup cannot bring back an erased account; the restore drill has been run on staging. *(Phase 5: the register and the gate are built, and the drill passes with real `pg_dump`/`pg_restore` in the test suite; the staging drill waits on U1)*
- [x] Every retention rule runs on schedule, in bounded batches, is idempotent, and is tested on both sides of its cut-off. *(Phase 5; finance periods per country wait on D3)*
- [ ] Every indefinite retention has a written justification (none proposed).
- [x] Privacy requests are tracked with due dates; overdue requests are visible; responses and refusals are recorded. *(Phase 4)*
- [x] Staff access to personal data is authorized by role and audited, reads included. *(Phase 6; every GDPR endpoint walked by role in Phase 7. Direct database access is outside the app: the staff policy, U9)*
- [ ] International transfers are documented with mechanism and, where needed, a transfer impact assessment.
- [ ] The breach runbook and register exist and the tabletop drill has been run.
- [ ] The DPIA screening is complete and, if required, the DPIA is done.
- [ ] Every Part B decision and every U-assumption is resolved before production sign-off.
