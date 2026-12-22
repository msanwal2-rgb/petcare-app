# Leash — handoff

For whoever picks this up next. Written at the end of **M10, adoption**, 2026-10-18 — the last module in the plan — brought up to date on 2026-11-08 after the client's first round of new work (§0b), on 2026-11-28 when the admin monitoring dashboard was finished (§0a), on **2026-12-03** when GDPR Phases 0, 1 and 3 were done, on **2026-12-04** when Phase 4 was done, on **2026-12-05** when Phases 5, 2 and 6 were done, and on **2026-12-06** when Phase 7 (walk, load test, sign-off report) was done (§0) and the signed-in sidebar was added (§0-NAV), and on **2026-12-08** and **2026-12-09** when phases 1, 2 and 3 of validation owned by the API were done (§0-VAL, §0-VAL2, §0-VAL3).

---

## 0-DEP. Deploying to the Linux host (2026-12-22, branch `deployment`)

STATUS §3-DEP has what landed; `deploy/README.md` ("The Linux host:
runbook") is the step-by-step. What to know:

- **It is live**: https://v2202612486280584006.luckysrv.de (Debian 13), with
  demo data. Deploy with `SSH_KEY=~/.ssh/leash_netcup_ed25519
  ./deploy/publish-linux.sh --deploy root@62.83.193.64` (add `--migrate` when
  there are new `db/changes`). The scripts support Debian and Ubuntu only.
- **Never `. /etc/os-release` in a script that has a `NAME` variable**: the
  file sets `NAME` too. That's how the first certificate was requested for
  "Debian GNU/Linux".
- **Nothing nginx serves may live under `/etc/leash`** (0750, the secrets).
  That's why `config.js` is in `/etc/leash-web`.
- **Never source `/etc/leash/api.env` in a shell.** The connection strings
  contain `;`. `migrate.sh` reads them with `grep`; systemd reads the file
  itself.
- **Line endings.** `core.autocrlf` is on, so the scripts are CRLF in the
  working tree. `publish-linux.sh` strips the CRs inside the bundle. Copying
  a script to the server any other way breaks it (`$'\r': command not found`).
- **Don't add `X-Forwarded-Host`.** Emailed links come from `App:Origin`,
  and nginx passes the real `Host` through.
- **A CSP change goes in two files**: `web/public/web.config` and
  `deploy/linux/nginx-leash.conf` (twice in that file: once at server level
  and once in `location = /index.html`, because nginx doesn't inherit
  `add_header` into a location that sets its own). `WebSecurityPolicyTests`
  fails if they drift.

---

## 0-VAL3. Validation owned by the API — phase 3 (2026-12-09, branch `api-validation`)

The web switched over (V6). VALIDATION_PLAN.md §9 has what landed, and STATUS
§3-VAL3 how it was walked. What to know before touching it:

- **Don't add a rule to the web.** If a form needs to refuse something
  early, call its `check*` wrapper (`X-Leash-Validate-Only`) and place the
  answer. A rule copied into zod or `lib/` is exactly the drift this phase
  removed. zod checks required fields only.
- **A message that lands in a toast instead of under its field** means the
  form's field map is missing that server path. Add it to the form's
  `*_PATHS` / `FieldMap`; don't rename the field.
- **The booking and appointment forms keep their problems until the person
  changes something** (`change()` clears them). A send that fails with a
  field issue goes back to the details step so the message is visible.
- **The availability editor blocks only on a refusal.** A failed or offline
  check doesn't lock the buttons forever. The hours key, not a timer, decides
  whether the shown verdict is current.
- **`lib/delivery.ts` and `lib/pricing.ts` are allowed to stay.** One is
  help-page copy, the other an instant estimate. Neither decides a button or
  a total.
- **Email: `.ValidEmail()`, never `EmailAddress()`.**
- **The walk tooling isn't in the repo.** It was a small DevTools-protocol
  driver run against a scratch API and database. To re-walk, run a scratch
  API on another port with `Cors__Origins__N` for the preview's origin, and
  publish today's hours as Naomi (the seed's vet days are in July).
- **What's next:**
  - merge `api-validation`;
  - Q1, Q2 and Q4 (VALIDATION_PLAN §6);
  - optionally, the API's postal code minimum (the reference has 3).

## 0-VAL2. Validation owned by the API — phase 2 (2026-12-09, branch `api-validation`)

`actions` on lifecycle records (V3) and check-without-saving (V4).
VALIDATION_PLAN.md §8 has what landed, and STATUS §3-VAL2 how it was
checked. What to know before touching it:

- **A status rule lives in `CheckMove`, once.** The bookings, appointments
  and applications services each have one `CheckMove` (plus
  `CheckReschedule`), called by the write and by `ActionsFor`. Editing a
  transition table or `ActorAllowed` changes both, which is the point. Never
  write a second copy of the rule for the action.
- **`ActionsContractTests` is a table.** A new status, move or role needs its
  row, or the "allowed ⇔ write succeeds" guarantee quietly stops covering it.
  The application table resets the listing and rival approvals before each
  case, because `actions` doesn't model those (they're the write's 409s).
- **Actions are absent, not empty, where they don't apply**: staff reading an
  order, a caretaker or vet reading a pet, a guest's booking confirmation.
  `WhenWritingNull`, so the JSON simply has no `actions`.
- **Validate-only short-circuits in the global filter**, which runs before
  action filters like `[RequiresCurrentTerms]`. So a plain write's `204`
  doesn't check terms; a `[RunsRulesWhenValidating]` action runs those
  filters too, as the write would.
- **A check that runs a create must not commit or send anything.**
  `CheckAsync` disposes an uncommitted scope. Anything the create does
  outside the scope (an email, a provider call) would escape. Today
  `CreateInAsync` does neither for bookings and appointments; keep it so, or
  don't call it from a check.
- **Guest checks never touch the account** (enumeration). If you're asked to
  check "is this email taken" early, that's a product decision with a rate
  limit attached, not a refactor.
- **What came next** was phase 3 (V6, §0-VAL3): the web reads `actions` instead of
  comparing `status`, shows server issues on each field, and deletes
  `lib/cancellation.ts`, `canCustomerCancel` in `lib/delivery.ts`,
  `lib/booking-priority.ts` and `stayProblem`. Q1, Q2 and Q4 in
  VALIDATION_PLAN §6 are still open. Q4 is built as recommended.

## 0-VAL. Validation owned by the API — phase 1 (2026-12-08, branch `api-validation`)

The client wants the API to own validation so the mobile app needn't copy it.
`VALIDATION_PLAN.md` has the analysis, the three phases and (§7) what phase
1 landed; STATUS §3-VAL has how it was checked. Branched from `main_newDev`
(`6803e2c`). What to know before touching it:

- **A new 409 needs a `ConflictCode`.** `ApiResults.Conflict(code, message,
  extra)` won't compile without one. Add a member to
  `Leash.Core/Validation/ErrorCodes.cs`, and never put `code =` in `extra`
  (a test fails if you do).
- **A new `Must(...)` rule should name its code**:
  `.WithErrorCode(IssueCodes.X)`, plus `.WithState(_ => new { max = N })` for
  a count. Otherwise it answers `invalid`. Built-in rules need nothing.
  ARCHITECTURE §2 Step 7 has the list.
- **Default messages are global.** `DefaultMessages.Apply()` (called from
  `AddLeashCore`) replaces FluentValidation's `LanguageManager` with an
  English one, so messages never name the C# property. In FV 12 the global
  manager is an interface without `AddTranslation`, so swap in a subclass;
  don't try to add translations to the existing one.
- **Never rename or remove a code.** `/config` publishes both lists, the web
  reads eight 409 codes by name, and an app-store build can't follow a rename.
- **A rule on `X!.Value` needs `.OverridePropertyName("X")`**, or its path is
  `x.value`. Two pet-edit rules had this bug.
- **Wrong-type errors are resolved by walking the body type**, not by reading
  System.Text.Json's message, which names the record rather than the field
  (ARCHITECTURE trap 18). A body parameter must be the action's
  `[FromBody]`/inferred body for this to name the field.
- **The validators are now a published contract.** They appear in the OpenAPI
  document (MicroElements), so loosening or tightening one changes what a
  generated mobile client accepts. Treat it like a DTO change.
- **The pet rules are stricter (V2)**: breed and photo required, weight 1–400.
  A test or seed that creates a pet over HTTP needs a breed and a photo.
- **Phase 2 is done** (§0-VAL2); phase 3 (V6) is next.

## 0-NAV. The signed-in sidebar (2026-12-06, branch `sidebar-nav`)

Every signed-in page now sits beside one sidebar; STATUS §3-NAV has what
landed and how it was checked. What to know before touching it:

- **A new page a signed-in person works in** needs two things in
  `web/src/lib/nav.ts`: its path in `APP_PATHS` (or it renders full width,
  without the sidebar) and, if it deserves a menu item, an entry in the right
  group. A new admin page goes in `ADMIN_GROUPS` with the staff role the API
  checks — the menu is courtesy, the endpoint is the guard.
- **"Current" is a prefix by default.** An item whose path is the parent of
  other items (`/dashboard`, `/dashboard/admin`, `/dashboard/admin/monitoring`)
  needs its own `current` test, or two items light up at once.
- **AdminShell no longer draws a menu.** Its job is the guard ladder and the
  heading.
- **Pages fill the width beside the sidebar** through one CSS rule
  (`.app-page > div > *` in `index.css`) that lifts the page root's
  `max-w-*`/`mx-auto`. It relies on PageTransition's `motion.div` being the
  only element between `.app-page` and the page: wrap a page in another
  element there and the rule misses it.
- **The dashboards are unchanged** (option A). Splitting them into pages
  (option B) is the client's call: it reverses §3-D's one-page-per-role design.
- **Walking it locally:** the scratch API must be built to its own folder
  (`dotnet build -o …`) while another API runs — a second `dotnet run` fails to
  copy over the locked DLLs and leaves `bin/` without its runtimeconfig. More
  than about 18 sign-ins from one address in a few minutes trip the login rate
  limit; clear `rate_limit_hits` on the scratch database between accounts.

## 0. The 2026-12-03 to 06 sessions — GDPR Phases 0–7 — read this first

### Phase 7 — walk, load test and sign-off (built; sign-off not met)

The last GDPR phase. **The software side is done; production sign-off is
not**, and cannot be from code: 11 of the 19 Part F lines are true, the
rest wait on the owner (U1–U9, the host), the lawyer, the accountant (D3)
and two drills on staging. **`docs/gdpr-signoff.md` is the place to start**
— each line, its evidence, who acts, the load numbers, and §5, the pack
for the lawyer.

**What changed:** `GdprAuthorizationWalkTests` (+11: nine callers × every
GDPR endpoint, plus a guard that fails when a GDPR route is not in the
walk); `ErasureRepository.RunBatchAsync` (a partitioned table's batch
probes by primary key); "this person's profile" compared with `=` in
`ExportPlan` and `ErasureRepository`; `015_privacy_lookup_indexes.sql`.
**1568 tests** now.

**Traps from Phase 7:**

- **A GDPR route added to the erasure, privacy or legal controllers must
  join `GdprAuthorizationWalkTests`** (a list entry with its role), or the
  guard test fails. Admin-controller GDPR routes are listed by hand — add
  them too.
- **Validators answer 400 before the role check.** A walk or test that
  wants to see a 403 must send a valid body.
- **`My*`/`Own*` profile subqueries are scalar** (`= (SELECT …)`): fine
  because `userId` is unique on the three profile tables. A profile kind
  that allowed several per person would need `IN` back.
- **Load numbers on this PC are disk-bound and noisy** — a fresh copy of a
  database is cold. Compare plans (`EXPLAIN (ANALYZE)` with a prepared
  statement, as the app binds parameters) before believing a timing.
- **Stats-diff seq-scan counting needs >10 s waits**: an idle backend
  flushes its statistics only after about 10 seconds.

**Before the next review-server deploy (owner):** run `015` on
`leash_review` after `014`.

**For the client:** `docs/client/Leash-GDPR-changes-and-open-questions.pdf`
(7 pages, no code) — what each phase changed, before and after, and the
questions for the owner, the lawyer and the accountant. Its source is the `.html`
beside it; after editing, print it again with
`msedge --headless=new --no-pdf-header-footer --print-to-pdf=<pdf> <html>`.

**What next:** `NEXT_PROMPT.md` was rewritten on 2026-12-06. The recommended
next feature is **S, the shelter dashboard** in the 2026-11-08 layout, with
the adoption gaps B1, B4 and B5 — its "short version" can be pasted as is.
Branch from `gdpr`; the next change script is `016`.

### Phase 6 — security, transfers and breach readiness (built)

Phase 6 is the commit after Phase 2's, on the same `gdpr` branch. The code
part is done; the rest is documents that wait on people — the owner's
answers (U1–U3, U5, U8, U9, the runbook's contacts), the lawyer, and a
tabletop breach drill with the client (`docs/breach-runbook.md` §8).

**What changed:** `014_staff_access.sql` (`staff_access_log`, append-only
by trigger); `IStaffAccessLog` / `StaffAccessLog`, called by seventeen
staff reads (`StaffAccessKinds`); `GET /admin/access-log`; the retention
rule `staff-access` (6 years); `StaffAccessPanel` on the admin user page;
the adoption form's children hint. Documents: `docs/processors.md`,
`docs/breach-runbook.md`, `docs/staff-data-policy.md`, `deploy/README.md`
§6–7, ARCHITECTURE's privacy-by-design checklist, lawyer questions 13–16.
**1557 tests** now (+31: `StaffAccessTests.cs`).

**Traps from Phase 6:**

- **A new admin read that shows people must call `IStaffAccessLog.RecordAsync`**
  after its role check (ARCHITECTURE §2 Step 1b), with a new
  `StaffAccessKinds` value and label. Filters: enum values and ids only;
  a text box through `StaffAccessLog.Typed`.
- **Tests that count rows after an admin GET** now see an extra
  `staff_access_log` row — it is not in `admin_audit_log` or the activity
  log, so existing counts there are unchanged.
- **`staff_access_log` refuses `UPDATE` and any `DELETE` younger than 6
  years**, even for you. Respawn's TRUNCATE is unaffected. To clean a dev
  database: `ALTER TABLE staff_access_log DISABLE TRIGGER
  staff_access_log_append_only`, delete, enable it again.
- **`Privacy:Retention:StaffAccessYears` cannot go below 6**: the trigger
  is the floor. Shortening it is a schema change.
- `OrderService` takes `IStaffAccessLog` as `staffAccess` — `access` there
  is `IAccessService`.

**Before the next review-server deploy (owner):** run `014_staff_access.sql`
on `leash_review` (after `013`) **before** starting the API from this
build.

### Phase 2 — notices, acceptances and consents (done)

Phase 2 is the commit after Phase 5's, on the same `gdpr` branch. The
owner chose to build it **without waiting for the lawyer**: every legal
document is a draft marked **DRAFT — PENDING LEGAL REVIEW**, and what the
lawyer must decide is in `docs/legal/lawyer-review-checklist.md`. The full
report is `docs/legal/PHASE_2_COMPLETION_REPORT.md`.

**What changed:** `013_legal.sql` (versioned `legal_documents`, frozen once
published; `terms_acceptances`, `notice_acknowledgements`, `consents`);
`LegalService`, `LegalPolicy` (`Legal:*`), `LegalController`,
`AdminLegalController`, `[RequiresCurrentTerms]`. Signup, Google sign-up
and both guest bookings send an `agreement` (terms id, notice id, age box).
The web app: `/legal/*`, the boxes, `LegalUpdatePrompt`, consents on Your
data, Admin → Legal. **1526 tests** now (+36: `LegalEndpointTests.cs`).

**Traps from Phase 2:**

- **Every signup and guest-booking request needs `agreement`** once a
  version is published, which the seed (D002) does. A test that creates an
  account sends `TestAgreement.Body`; a Google sign-up in a service test
  validates one first (`AuthServiceTests.Google`).
- **A published `legal_documents` row cannot be updated or deleted** — the
  trigger refuses, even for you. Respawn's TRUNCATE is unaffected. To
  clean a dev database: `ALTER TABLE legal_documents DISABLE TRIGGER
  legal_documents_frozen`, delete, enable it again.
- **Change a draft in `docs/legal/`, then run `node db/devseed/legal-seed.mjs`**
  so D002 (dev and tests) shows the same text; the API embeds the same files
  for "From repository text".
- **A new endpoint that starts something** gets `[RequiresCurrentTerms]`
  (ARCHITECTURE §2 step 6); a privacy right never does.
- **The update prompt opens on any 409 `terms_required`**: the API client
  fires `leash:terms-required`.

**Before the next review-server deploy (owner):** run `013_legal.sql` on
`leash_review` (after `012`), then publish the first versions from Admin →
Legal as pending review (deploy/README.md).


### Phase 5 — retention, the deleted-accounts register, the restore gate (done)

Phase 5 is the commit after Phase 4's, on the same `gdpr` branch. The owner
approved **D7** (the activity log gets periods instead of "forever") and
chose the recommended answers for D8–D10, D14 and D17. **U1** (the
production host, database, backups and region) is not chosen; everything
was built to work on any host, and only the staging restore drill waits.

**What changed:** `PrivacyRetention` (run by `PrivacyRetentionWorker` every
6 hours) applies 16 rules (`RetentionRules`), including erasing unclaimed
guests (D9) and accounts unused for 3 years after a warning (D8) through
the Phase 3 job. Every erasure now writes the account's id first to a
**deleted-accounts register** in a database of its own (`IDeletionRegister`,
`ConnectionStrings:Register`). At start the **restore gate**
(`RestoreGateCheck`) refuses to boot if an erased account is back, and
`dotnet Leash.Api.dll --reconcile-restore` erases it again. Admin →
Retention shows it all. `012_retention.sql`. GDPR_PLAN.md Phase 5 has the
full list and the departures. **1490 tests** now (+16 net:
`RetentionTests.cs`, `RestoreDrillTests.cs`; the fulfilment job's two
webhook-purge tests went with the purge).

**On a new PC or a fresh database:** `createdb petapp_register` (owner
`leash`) — `appsettings.Development.json` points at it. Without it the API
still starts in Development (no register), but the gate and the register
step do nothing. The test fixture creates `petapp_test_register` itself.

**Before the next review-server deploy (owner):** run
`db/changes/012_retention.sql` on `leash_review` (after `011`), and add a
register to `appsettings.Production.json` — `ConnectionStrings:Register`
to a database of its own, or `"Privacy": { "Register": { "Provider":
"none" } }` — **or the API will not start** (deploy/README.md).

**Traps from Phase 5:**

- **The register is a different database on purpose.** Never point
  `ConnectionStrings:Register` at the main one (`RegisterSetup.Choose`
  refuses): a restore of the main database would roll the register back
  with it, which is the thing it exists to prevent.
- **`ErasurePlan`'s first step is now `deletion-register`.** Tests that
  count or index the steps start at it; a new step goes after it.
- **The restore drill needs `pg_dump` and `pg_restore`**: `LEASH_PG_BIN`,
  the `PATH`, or the newest `C:\Program Files\PostgreSQL\*\bin`. It
  creates and drops a scratch database, so the test login needs
  `CREATEDB`.
- **`LeashApp` sets process-wide environment variables** (connection
  strings, `Privacy__Retention__Enabled=false`). A test that boots the API
  on another database must set them back afterwards, as the drill does.
- **The retention worker is off in the integration tests**; tests call
  `IPrivacyRetention.RunAsync(now)` with a chosen clock instead.
- **A new table with personal data needs a retention rule or a reason it
  has none** — the map's retention text is what the admin page and
  `docs/personal-data.md` show. A new rule goes in `RetentionRules.All`, in
  `PrivacyRetention.RunAsync`, and in `RetentionTests` on both sides of
  its cut-off.
- **The dev seed still has 4-decimal coordinates**: only rows written
  through `UserRepository` and rows `012` touched are rounded. Seeding a
  fresh database leaves the seed's values until the person saves their
  profile.
- **To run a subset while the full suite runs**, `LEASH_TEST_DB` still
  works; the register follows it (`<db>_register`, or
  `LEASH_TEST_REGISTER_DB`).


### Phase 4 — the privacy rights workflow (done)

Phase 4 is the commit after Phase 3's, on the same `gdpr` branch.

**What changed:** "Your data" (`/account/data`) downloads a copy of
everything held (HTML or JSON) or the portable file (JSON), takes
correction, restriction and objection requests, and changes the email
through a link sent to the new address. Staff with the new **`privacy`**
role answer every request in the register (Admin → Privacy), most overdue
first. The pieces: `ExportPlan` (which rows are the person's),
`ExportDocument` (the files), `PrivacyService`, `PrivacyRepository`,
`PrivacyController`, and the staff routes in `AdminController`.
GDPR_PLAN.md Phase 4 has the full list and the departures. **1474 tests**
now (+28: `PrivacyTests.cs`, `ExportPlanCoverageTests.cs`, one in
`BusinessMonitoringTests`).

**Before the next review-server deploy (owner):** run
`db/changes/011_privacy_requests.sql` on `leash_review` (after `010`), and
give whoever answers privacy requests the `privacy` staff role (Admin →
Users → the person → Staff roles). Already applied to `petapp_dev`.

**Traps from Phase 4:**

- **A column the map marks exportable must be returned by an `ExportPlan`
  section**, or `ExportPlanCoverageTests` fails. A new table with personal
  data usually needs a new section: say which rows are the person's
  (`Where`), whether they wrote them (`Provided`), and, for rows someone
  else wrote, which columns are the person's (`Only`).
- **The files are never stored.** Each download reads the database again,
  in one repeatable-read snapshot. Don't add a cache or a temp file: the map
  says "not stored", and the plan's reasons are in GDPR_PLAN.md.
- **Completing an erasure request calls `IErasureService.EraseAsStaffAsync`
  outside the request's own transaction**, then closes the request from a
  fresh read: the erasure step empties the request's own `contactEmail` and
  `details`, and writing back the old copy would restore them.
- **The tests share `petapp_test`.** To run a subset while the full suite
  runs, point `LEASH_TEST_DB` at another database (`createdb` it first, drop
  it after).

### Phase 3 — erasure, resumable and verified (done)

Phase 3 is the commit after Phase 1's, on the same `gdpr` branch. Phase 2
(notices) was skipped for now: it waits on the lawyer's drafts. The owner
chose Phase 3 on the recommended answers:

- **Client**: D1, D2 and D4–D6 at their defaults.
- **Accountant (D3)**: invoice and payment data only, finance staff only,
  per country and document type.
- **Lawyer (B1)**: Leash controls the pet's health record and deletes it;
  shelters are independent controllers.
- **Lawyer (U6, U7)**: the vet's or shelter's own duty, in their own
  records; Leash keeps a pseudonymized outcome.

D3, B1, U6 and U7 stay **open** in `Decisions.cs` until confirmed.

**What changed:** a person can delete their account (`/account/delete`, now
or in 7 days, cancellable by an emailed link), and every deletion, admin
ones included, runs one resumable, verified erasure job
(`ErasureService`, `ErasureRunner`, `ErasurePlan`, `ErasureWorker`). Audit
summaries name accounts by id (G3). GDPR_PLAN.md Phase 3 has the full list
and the departures. **1446 tests** now (+30, `ErasureTests.cs`).

**Before the next review-server deploy (owner):** run
`db/changes/010_erasure.sql` on `leash_review` (after `009`). Already
applied to `petapp_dev` on this PC. The erasure worker is on by default
(`Erasure:Worker:Enabled`); deploy/README.md §5.

**Traps from Phase 3:**

- **Admin delete now refuses an account with live work** (a 409 listing it)
  unless given a `reason`. A test or script that deletes a seeded account
  (u1, u7…) must pass one: the seed gives them bookings and visits.
- **`restricted_for_erasure` is a new account status.** It counts as gone
  (`AccountStatus.IsGone`) for public reads and new bookings, and as not
  signed in. Staff can only verify it or sign it out until the deletion is
  done or cancelled.
- **The integration tests turn the worker off**
  (`Erasure__Worker__Enabled=false` in `LeashApp`) and drive
  `IErasureRunner` directly. A test that needs a due job worked calls
  `RunDueAsync`.
- **Don't clear the session store before navigating away from a guarded
  page.** React Router keeps the old page mounted while a lazy page loads,
  so its `RequireAuth` redirects to /login first. The delete page navigates,
  and the landing page clears the session.
- **Staff accounts don't use the demo password.** The walk swapped Priya's
  hash for the demo one in a backup table and put it back afterwards; a
  test sets it the same way (`ErasureEndpointTests`).
- **The walk** drove headless Edge over the DevTools protocol from a
  Node script. `Page.javascriptDialogOpening` answers the console's confirm
  and reason prompts, and `Network.getResponseBody` reads the dev cancel
  link. The sign-up rate limit (`rate_limit_hits`) trips after a few
  runs.

### Phase 1 — third-party leaks and safe defaults (done)

**All GDPR work goes on one branch, `gdpr`** (the owner's rule): one
commit per phase, rehman427, no trailer, not pushed. The owner merges it.
Phase 1 is the commit after Phase 0's.

**What changed for a visitor:** no page loads anything from another host
except Stripe on the card step. Fonts come from Fontsource (`web/src/fonts.ts`),
photos from `web/public/photos`, and the CSP in `web/public/web.config`
refuses any other host. Pet photos and avatars must be one of our photos
(`OwnImages`; the client chose option 1). Emailed links carry `#token=…`.
GDPR_PLAN.md Phase 1 has the full list; STATUS §3-GDPR the summary. **1416 tests** now
(+47: `ThirdPartyLeakTests`, `WebSecurityPolicyTests`, one in `AuthServiceTests`).

**Before the next review-server deploy (owner):**

1. Add `"Email": { "Provider": "none" }` to the server's
   `appsettings.Production.json`. **Without it the API will not start**:
   outside Development, no Resend key now means a refusal, not a silent
   log (`EmailSetup`).
2. Run `db/changes/009_own_images.sql` on `leash_review` (data only; set
   `PGCLIENTENCODING=UTF8`). Already applied to `petapp_dev` on this PC.
3. Real email later: add the sending domain in Resend's **EU region**
   first (U2). Code can't choose the region.

**Traps from Phase 1:**

- **Port 5173 on this PC is not Leash.** Another project's Vite listens on
  `[::1]:5173` ("First Digital Healthcare"). Run Leash's Vite on **5174**
  (`npx vite --port 5174 --strictPort`; the API's CORS allows it) and leave
  5173 alone.
- **`AddLeashCore` takes the environment name** now
  (`AddLeashCore(config, env.EnvironmentName)`), because email setup depends
  on it. A new host or test harness must pass one.
- **A picture is a path, not a URL.** New stock photos go into
  `web/public/photos/<unsplash-id>.jpg` (plus `thumb/` if the pet form
  offers it) and into `photos.ts`; `ThirdPartyLeakTests` checks every named
  file exists.
- **Import Stripe from `@stripe/stripe-js/pure`**, never the package root
  (`import type` is fine). The root injects Stripe.js on import.
- **The CSP lives in IIS's `web.config`**, so the Vite dev server doesn't
  enforce it. Change it and `WebSecurityPolicyTests` together. `connect-src`
  is open on purpose (the API address is set per server in `config.js`).
- **The walk** used headless Chrome's net log
  (`--log-net-log=…` with `--dump-dom`). Chrome's own autofill service
  (`content-autofill.googleapis.com`) shows up on pages with forms. It comes
  from Chrome, not from Leash; `--disable-features=AutofillServerCommunication`
  removes it.
- `psql` on this PC needs `PGCLIENTENCODING=UTF8` for the seed files (the
  console code page is WIN1252).

### Phase 0 — inventory and guardrails (done)

**The GDPR work has started.** The brief is `GDPR_PLAN.md` (eight phases,
0–7); STATUS §3-GDPR has the phase table. **Phase 0 — inventory and
guardrails — is done**, on branch **`gdpr`** (one commit, rehman427,
no trailer, not pushed; the owner merges it into `main_newDev`). It was built
on a second PC (`NEW_PC_SETUP.md`), which has **PostgreSQL 19** at
`C:\Program Files\PostgreSQL\19\bin` rather than 18 — `verify.sh` is
unaffected (it diffs two dumps from the same `pg_dump`), but regenerate
`petapp.sql` for a schema change on a PostgreSQL 18 machine, so its header
keeps matching CI.

**What landed** (no behaviour change — no schema, no endpoint, nothing the
running app reads):

- `API/src/Leash.Core/Privacy/` — **`PersonalDataMap`**: a rule for each of
  the 474 columns in 37 tables and 19 locations outside PostgreSQL;
  purposes (`Purposes.P1`…`P18`) and decisions (`Decisions.D1`…, `U1`…`U9`)
  as typed references; the checks (`PersonalDataChecks`) and the document
  renderer (`PersonalDataDocument`).
- `PersonalDataCoverageTests` (24) + `PersonalDataDocumentTests` (3) — **1369
  tests now**. They fail on an unmapped column, a stale rule, unflagged free
  text, an exportable credential, or an integration in the source with no
  external location (config keys, HTTP clients, hosts, cookies, browser
  storage, **any new web dependency**). Each check has a proof test.
- `docs/personal-data.md` (generated) and `docs/dpia-screening.md` — both
  provisional, for the client's lawyer.
- `GDPR_PLAN.md`: Phase 0 marked done with what landed and the revised
  assumptions; **G21** (tokens in URL query strings) and **G22** (the
  background-check note kept forever) added to A2, not fixed; U4, U8, U9
  findings in A4.

**Open, waiting on people:** the owner's answers to U4, U8, U9 (GDPR_PLAN.md
A4 says exactly what to ask); the client's D1–D17; the lawyer's review of the
two documents.

**Next: Phase 2** (notices, acceptances and consents), once the owner has
the lawyer's *draft* notice and terms, or **Phase 5** (retention, backups,
deletion tombstones), which needs U1 (where the backups live).

**Traps from Phase 0:**

- **A new column, integration, cookie, browser store or web package needs
  its map rule in the same commit** (ARCHITECTURE §2, step 1b). The failure
  message names what is missing. Add the rule in schema column order — a
  test pins the order.
- **After changing the map, regenerate the document**: from `API/`,
  `UPDATE_PRIVACY_DOCS=1 dotnet test --filter PersonalData`, and commit
  `docs/personal-data.md` with the change. In Git Bash the variable prefix
  works as written; in PowerShell set `$env:UPDATE_PRIVACY_DOCS = '1'` first
  and remove it after.
- **The integration scan reads the source, skipping comment lines** and
  `Leash.Core/Privacy/` itself. A URL in a string literal counts even if it
  is never fetched — add it to `HostsNeverContacted` only when it truly is
  never contacted (an XML namespace, a reserved example domain).
- **The free-text check works by column name.** A column called `reason`,
  `notes`, `title`… that really holds a code needs
  `structuredBecause: "why"` on its rule (`refunds.reason` is the example).
- **Static fields across a partial class initialise in no promised order** —
  the map's lists are `Lazy`; keep them that way.
- **Python is not installed on this PC**; Git Bash `sed`/`awk` do the
  scripted edits.

---

## 0a. The 2026-11-28 session — admin monitoring

The client asked for an **admin monitoring area**: an Overview (API
success/failure graphs, booking and money leaderboards), Activity (every
business action), Errors (server and browser), and API requests (every call,
who, IP, source). It must be filterable, paginated and fast as the data grows.
The plan was approved with the owner's decisions: **admin only**, **retention**
requests 30 d / errors 90 d / activity forever / hourly summaries 13 months,
**Recharts** loaded only on the monitoring pages, and **browser errors
included**. All of it is in **STATUS §3-MON**: the design, the six phases, and
what landed.

**Done and committed (on `main_newDev`, rehman427, no trailer, not pushed):**

- **Phase 0** (`789edd0`): schema `006_monitoring` (applied to `petapp_dev`
  and `leash_review`), the partition and retention job, the trusted-proxy IP
  fix, `IRequestContext` and source detection.
- **Phase 1** (`1fc0798`): the request log — middleware → bounded
  queue → `RequestLogWriter` (binary `COPY` + hourly upsert); three admin
  routes under `/admin/monitoring/`; the **Monitoring** page (tiles, success
  and failure charts, p95, routes) and the **API requests** page; Recharts
  3.10.1 in its own chunk. No schema change.
- **Phase 2** (`6f57d39`): the error log — `UseExceptionHandler`
  (500 in the envelope with `requestId`), `ErrorLogLoggerProvider` (Error and
  Critical logs; jobs filed by category), `POST /client-errors` + the SPA's
  route error page and global handlers, scrubbing, fingerprinting, the
  **Errors** tab with resolve / ignore / reopen (audited; a resolved problem
  reopens by itself). No schema change.
- **Phase 3** (`ccd67da`): the activity log — `IActivityLog` writing
  `activity_events` **inside each action's own transaction** (74 actions,
  `Models/Enums/ActivityActions.cs`), every audited staff action mirrored as
  `admin.*` by `IAuditLog`, the **reflection coverage test** (every mutating
  endpoint records activity or is a listed exception), the **Activity** tab and
  the admin user page's Activity section. Names are filled in when read; account
  deletion clears that account's addresses from the log; a staff refund's audit
  commits with the refund row, before the provider is called. No schema change.
  STATUS §3-MON "Phase 3" has the detail.
- **Phase 4** (the commit after): the business section of the Monitoring page —
  `GET /admin/monitoring/business` (tiles against the previous span, six top-10
  boards: who books, who is booked, who earns, who spends), the **Bookings and
  money** section with an include-declined-and-cancelled toggle, table views,
  bars that open the person's Activity. Schema **`007_created_at_indexes`**
  (`createdAt` indexes on `bookings`, `vet_appointments`, `payments`, measured
  on a 2.5M-row scratch database), applied to `petapp_dev` and `leash_review`.
  STATUS §3-MON "Phase 4" has the definitions and the numbers.
- **Phase 5** (the commit after): the load test on a scratch `leash_load`
  (10M requests over 30 days, 2M actions over 12 months, 55k errors, 1M
  bookings and visits, rows in time order; dropped afterwards). It found
  the charts **failing** at that volume — the summary series and route
  table ran a per-bucket rescan (30 days 4.9 s through the API, over the 5 s
  timeout for 400) — now one grouped pass with `work_mem` 32 MB in the read
  (30 days 256 ms, routes 133 ms); and five filters with no index (a rare
  route 771 ms, slower-than-5 s 4.9 s, a method, acting as staff, a chart's
  source) — schema **`008_monitoring_filter_indexes`**, applied to
  `petapp_dev` and `leash_review` (all now 4–128 ms). The maintenance job
  drops a 337k-row day in 11 ms. Every page walked as Priya, Tom, Rosa and
  Maya at 1280 and 390 px. STATUS §3-MON "Phase 5" has every number and
  the three reads left as they are.

**The monitoring dashboard is done.** 1342 tests pass; web build,
`oxlint --deny-warnings` and `verify.sh` are clean.

**The brief for Phases 3–5, with a paste-in opener and the database notes
(what 006 did, partitions, retention, how to write a change script), is
`MONITORING_PROMPT.md`.**

**On the server:** `leash_review` already has `008`; any other database at
`007` needs it (`deploy/README.md`, Database — on a big `api_requests`,
build the indexes by hand first without blocking writes), then the usual
`.\deploy\publish-iis.ps1` from an elevated shell.

**Traps from Phase 5:**

- **A read over `api_stats_hourly` groups in one pass.** Sum each histogram
  bucket inside the GROUP BY (`SummedHistogram`); never unnest into a CTE
  and pick buckets back out with a correlated subquery — the planner reruns
  the CTE per bucket. Keep `SummaryMemory` (`work_mem` 32 MB, transaction
  local) on any new read that groups the summaries.
- **A new filter on a log list needs an index or a measurement.** The
  capped count reads the whole window when fewer than 10,000 rows match, so
  a filter the indexes cannot serve costs a full scan of up to 31 days
  (10M rows) per page view. Time it on a load database before shipping it.
- **The load generator wrote `api_stats_hourly` in hash order** at first,
  9 rows a block instead of ~48, and the charts read 5× the pages; real
  rows arrive hour by hour. `CLUSTER` on the primary key fixed the copy. A
  future load test should insert in time order from the start.
- **Headless Chrome crashed** moving one signed-in session from 1280 to 390
  px for some accounts (not reproducible directly, no leak). Run each
  width as its own session.
- **Bash will not set an environment variable with a dot in its name**
  (`Logging__LogLevel__Npgsql.Command`): use `env "NAME=value" cmd`. Git
  Bash rewrites an argument starting with `/` into a Windows path: set
  `MSYS_NO_PATHCONV=1`.

**Traps from Phase 4:**

- **"Settled" payments are one rule now**, `PaymentStatuses.Settled` (paid,
  partially refunded, refunded, disputed — net of `amountRefundedCents`). The
  owner dashboard and the Overview both use it; change it there, nowhere else.
- **Everything on the Overview counts by `createdAt`** (when booked). There is
  no completion time on bookings or visits; if the client ever wants "earned
  this month by completion", that needs a `completedAt` column first.
- **A control whose state lives in the URL lags its click**: React Router
  applies `setSearchParams` a moment later, so a controlled checkbox snaps back
  and Playwright's `check()` fails. Keep local state and adjust it during
  render when the URL changes (`AdminMonitoringPage`'s `BusinessSection`);
  `oxlint` refuses the `useEffect` version.
- **Walk data outside the seed's dates**: the seed's bookings are mid-2026,
  outside every range the Monitoring page offers. The Phase 4 walk inserted
  `walk4-` rows dated this week and deleted them; do the same.

**Traps from Phase 3:**

- **A new mutating endpoint must record activity** in its service, inside its
  transaction (`activity.RecordAsync(new ActivityEntry(ActivityActions.X, …), scope, ct)`),
  and be added to `ActivityCoverageTests.Recorded` — or to `Exceptions` with
  the reason. The test fails otherwise; that is the point.
- **A new audited staff action needs an `admin.*` entry** in `ActivityActions`
  (`Admin("the.action", "Label")`). `IAuditLog.RecordAsync` throws for one
  without, and the staff action rolls back.
- **Summaries are templates**: `{actor}` and `{subject}` are replaced at read
  time. Never put a name, an email, a phone number, message or review text, or
  health-record content in a summary or metadata; user-supplied words (a pet's
  name) go through `ActivityText.Literal`.
- **`jsonb::text` prints `"key": value` with a space.** `ActivityEndpointTests`
  compacts it in its query; compare against that, or parse.
- **An order move's actor is `OrderMove.By`**; leave it null only for the
  system (settlement, the fulfilment job).
- **`CreateInAsync` takes a `GuestOrigin`** for the guest flow, so the shared
  create path records `guest_booking.requested` instead of `booking.requested`.

**Traps from Phases 0–2:**

- **An unhandled exception no longer reaches ASP.NET's developer page** —
  the exception handler answers first, in every environment. The exception
  is still logged to the console (the handler middleware's own line) and
  recorded in the Errors tab.
- **`ErrorEndpointTests` adds a test-only controller** (`ThrowingController`,
  `/api/v1/test-only/throw/{id}`) as an application part through
  `WithWebHostBuilder`; the real app never has it.
- **`LeashApp` turns the error log's writer off too**
  (`Telemetry__Errors__WriterEnabled=false`); tests flush `IErrorLog`.
- **The SPA's crash reporter must never call the API client** that throws
  `ApiError`s — it uses its own fire-and-forget `fetch` (`api/clientErrors.ts`),
  so a failing report cannot become another report.

- **A cancelled request is not a server error.** A browser navigating away
  cancels its fetches; the cancellation surfaces as an exception, and the
  request log first recorded two of them as 500s. It checks
  `RequestAborted` first and records **499**. Phase 2's exception handler
  must make the same distinction, or every page change looks like an outage.
- **`LeashApp` turns the request log's writer off**
  (`Telemetry__Requests__WriterEnabled=false`); a test that reads
  `api_requests` flushes `IApiRequestLog` itself. The middleware still queues.
- **Dapper sends `TimeSpan` as SQL `time`** (ARCHITECTURE §9 item 15).
- **`npm audit --audit-level=high` now fails on `vite` 8.3.0 and `zod` 3.x** —
  both were already installed; the advisories are new. CI runs that step
  (STATUS §4).

- **Never regenerate `petapp.sql` from `petapp_dev` again.** The telemetry
  job creates dated partitions there at run time (`api_requests_p20261128`,
  `activity_events_p202611`); they are not schema. Dump a scratch database
  built from `petapp.sql` + the new script (ARCHITECTURE §2 step 1), then
  convert to LF, because pg_dump on Windows writes CRLF.
- **Stored strings in a change script must be ASCII** (or the script sets
  `client_encoding`): psql on Windows read 006's em dash in a `COMMENT ON` in
  the console code page and `verify.sh` reported drift.
- **The caller's IP is `ClientIp.Of(HttpContext)`, nothing else.** The old
  "first `X-Forwarded-For` hop" was caller-written, so a spoofed hop dodged
  every per-client rate limit. `LeashApp` trusts `10.0.0.0/8`
  (`Network__TrustedProxies__0`), and `AdminEndpointTests`' "who and from
  where" relies on it.
- **Tests that create partitions use their own far-off years.** Respawn
  empties tables between tests but does not drop them, so partitions survive
  into the next test. `TelemetryMaintenanceTests` uses 2032–2038.
- **The web app deliberately sends no source header** — it would add a CORS
  preflight to every GET. The API recognises browsers by `Origin` /
  `Sec-Fetch-Mode` / `Referer`; the mobile apps will send `X-Leash-Platform`.

Admin sign-in for walking the monitoring screens: `priya.raman@example.com`
with `STAFF_PASSWORD` from the root `.env.local`.

---

## 0b. The 2026-11-08 session

**Done and committed** (all on `main_newDev`, rehman427, no trailer, not pushed):

| Commit | What |
|---|---|
| `68bc20b` | Dashboards (STATUS §3-D): three cards counted by the API (`/vets/{id}/stats`, `/caretakers/{id}/stats`, `/me/stats`), the schedule lists' `?from=&to=&status=` window, the shared Upcoming + calendar + day panel, vet **reschedule** (`POST /appointments/{id}/reschedule`, owner notified in-app and by email) |
| `1745cdb` | Vet booking stores slot times in the owner's zone, not UTC |
| `e5f4230` | **Availability editor** on the vet and caretaker profile pages (STATUS §3-AV); the booking calendar is a real month calendar; stricter availability validation |
| `c13fa40` | Upcoming as a card row above a full-width calendar; the day panel scrolls into view |
| `07f2f4f`, `a9f9a8d` | Calendar motion: the day box flies into the panel on every opening, gliding selection, pointer, directional content slide |
| `93e9fa4` | **The server checks every booking and visit against the published calendar** (STATUS §3-G) — signed in or not, 409 `not_available`; requests carry `utcOffsetMinutes`; the caretaker form shows the calendar |
| `2115c01` | **Guest booking API** (STATUS §3-G): `POST /guest/bookings`, `/guest/appointments`, `/auth/set-password`; guest/pending users who cannot sign in; the set-password link; guests emailed by the outbox; `guestContact` for the provider |
| (the commit after) | Guest booking screens (login "Continue as guest", the guest form, `/booking/requested`, `/set-password`) and these docs |

1150 tests pass; web build, `oxlint --deny-warnings` and `verify.sh` are clean.
No schema change — `db/changes` still ends at 005.

**Next:** the **shelter dashboard** is the one dashboard not reworked. The
client has not given its brief — ask what they want before building. Reuse
`web/src/components/dashboard/schedule/` (`ScheduleOverview`, `StatCards`,
`ProfileStrip`) the way the vet, caretaker and owner dashboards do. Anything
else the user brings comes through `FEATURE_PROMPT.md`.

**`petapp_dev` right now:** Dr Ruiz (v1) has Mon–Fri published to early
January plus Saturday 5 December — the only bookable provider; every other
vet and caretaker has only the seed's July 2026 days until someone opens days
in the editor. All seeded bookings and visits are June–July 2026, so
"Upcoming" reads 0 everywhere; page the calendar back to July. Test rows made
during the walks were deleted and v1's response rate recomputed. Since §3-G
the server refuses bookings outside published days, so **only Dr Ruiz can be
booked** on `petapp_dev`. The guest-booking walk's rows were all removed.

**New traps from this session:**

- **Booking now needs published days — in tests and in `petapp_dev`.** A
  suite that books must open the provider's calendar first
  (`Infrastructure/Calendars.cs`: `OpenCaretakerAsync`, `OpenVetAsync`,
  `SetCaretakerDayAsync`…), and book at a fixed hour (`Calendars.DaysAhead(3,
  10)`) rather than "now + 3 days", or a vet visit can straddle midnight UTC.
  On `petapp_dev` no caretaker has future days: open some in the editor (or by
  SQL, then remove them) before walking a caretaker booking.
- **Guest routes are rate-limited in the database** (`rate_limit_hits`,
  buckets `guest-booking:*`, `auth:set-password`): five guest bookings an hour
  from one machine. A repeated walk hits it — clear those buckets.
- **A guest is a user with `status` guest/pending and no password.** Anything
  new that reads `status` must decide what it means for them (login, Google
  linking, the outbox and admin "reactivate" already do). `AccountStatus.IsUnclaimed`.
- **Headless walks: lazy pages render a skeleton first** — wait for text on
  the page, not for the URL, before asserting.
- **`node -e` with JSX or apostrophes breaks in the Bash tool** — write a
  script file in the scratchpad and run that.

- **The user runs their own servers** — the API from Visual Studio on :5001,
  Vite from a VS Code terminal on :5173 or :5174 (`Cors:Origins` in their
  uncommitted `appsettings.Development.json` allows 5174 — never commit that
  file). Check who owns a port before starting anything
  (`Get-NetTCPConnection -LocalPort …` → `Win32_Process` parent chain); if
  theirs is up, use it. Never stop their processes.
- **Stopping a background shell does not stop `npm run dev` or `dotnet run`
  under it** — the node/dotnet child survives and keeps the port. Clean up with
  `taskkill /T /F /PID <the npm or dotnet parent>` after confirming it is yours.
- **AnimatePresence revives an exiting child with the same key** — state set
  once at mount does not run again. The day panel's flight therefore follows
  its `origin` prop (DayPanel.tsx). Anything else animated on mount inside an
  AnimatePresence needs the same care.
- **Headless walks: scroll well past 8px before clicking.** The site header
  shrinks at 8px of scroll and can loop by 1px at that exact point (STATUS §4),
  which makes Playwright report "element not stable".
- **FluentValidation names a `x!.Value` rule `x.Value`** — use
  `.OverridePropertyName("x")` so the envelope's `path` matches the field.
- **No Python on this machine**, and long heredocs with backticks can break the
  Bash tool — write files with the editor instead.

This file is the short version and the things that are true *right now*. It does
not repeat the permanent docs — read them in this order:

| | |
|---|---|
| `STATUS.md` | What is done, what is next, what is open, what is decided. **Start here.** |
| `ARCHITECTURE.md` | How the code is organised and how to add a feature. **Read before writing code.** |
| `REQUIREMENTS.md` | The durable spec. §9 is M7. |
| `BUILD_PLAN.md` | Order of work, the decisions, the risks. §0 is where the plan stands. |
| `API_CONTRACTS.md` | Every endpoint of the reference implementation. |
| `NEXT_PROMPT.md` | The next session's brief: the client's decisions to fill in (§1), the work for each answer (§3), and the owner's deploy steps (§5). |
| `FEATURE_PROMPT.md` | A fill-in prompt for any later improvement or new feature: how the API and web app are laid out, the rules, and the steps. |

---

## 1. Where the history is

Everything is committed; the working tree is clean. Commits after
`727490f` (the IIS deployment) are local until the owner pushes — the owner
pushes, never the session.

Two local-only backup refs from the pre-M0 authorship rewrite still exist —
`backup/main_newDev-pre-rewrite` and `backup/main_newDev-pre-name-rewrite`.
Never pushed. Delete them when the old hashes no longer need to be recoverable.
**No `Co-Authored-By` or other Claude trailer** on any commit — the history was
rewritten without them on purpose.

---

## 2. Where the build is

**All 11 modules** (M0–M10), the landing page, the UI parity pass, release
hardening, and an IIS deployment (`deploy/README.md`).

```bash
cd API && dotnet test        # 1369 passing, ~10–20 min
cd web && npm run build && npx oxlint src --deny-warnings
./db/verify.sh               # must print ✓ IDENTICAL
```

All three green at the end of M10, and again on 2026-11-28. Change scripts
run to `007_created_at_indexes` (§0); **008 is next**.
`petapp_dev` and `leash_review` are both at 007 (`leash_review` is updated by
hand — deploy/README.md). `psql` and `pg_dump` are at
`C:\Program Files\PostgreSQL\18\bin` and are not on PATH.

The architecture since `727490f`: **two sites**. The SPA reads the API's
address from `web/public/config.js`; the API allows the SPA in `Cors:Origins`;
every call sends `credentials: "include"`. In development Vite on :5173 calls
the API on :5001 directly — there is no `/api` proxy. Keep new endpoints
working cross-origin; do not revert this.

---

## 3. What to do next

**The client's work since M10 is in §0** — dashboards (vet, caretaker, owner)
and the availability editor are done; the shelter dashboard waits for a brief.

**Still outstanding from before: the redeploy** — the one hardening step this session could not do,
because writing to `C:\inetpub` needs elevation. From an elevated PowerShell
at the repository root: `.\deploy\publish-iis.ps1`. It keeps the server's
`config.js` (currently a Cloudflare tunnel address) and
`appsettings.Production.json`. `leash_review` already has scripts 001–005.

There is no next module. M10 was the last. **What happens next depends on the
client**: `NEXT_PROMPT.md` §1 is a checklist of their decisions (payments,
adoption screens, R7, refills, other gaps) to fill in, and §3 says exactly what
to build for each answer. A session started without answers does only the
owner's operational steps.

Two facts settled on 2026-10-18, so nobody re-investigates them: **Stripe is
set up exactly as in the reference** — real Stripe code, demo provider on, no
keys, never run against Stripe in either app — and **every adoption screen gap
in STATUS §3-M10 exists in the reference too**.

**Watch the first CI run.** `.github/workflows/ci.yml` has never run on GitHub;
every command in it passes locally. The likeliest surprise is the PGDG apt
step.

### Owner decisions still open

- **One refill per unit** (STATUS §4) — leave it as built.
- **R7 — who may override the live-engagement refusal** (STATUS §3-M10): built
  as the reference, the shelter.
- **Four adoption screen gaps the reference has** (STATUS §3-M10): no listing
  management or reversal UI, the applicant cannot see a paid fee, the
  Approve/Decline buttons, "Not yet listed". Left as ported until told.

---

## 4. Decisions that are settled — do not re-open them

`STATUS.md` §5 is the full list. The ones most likely to be "fixed" by mistake:

| | |
|---|---|
| **`refillsLeft`**: 0 = exhausted, null = no limit, **spent at checkout** | One refill per unit is pending the owner's confirmation |
| **Deleting a pet with clinical history is a 409** | Not a bug. Soft delete is a later pass |
| **No booking cancellation cutoff, no penalty** | Only the 12-hour warning (C14), not built yet |
| **A cookie copied before sign-out keeps working** | Deliberate. Do **not** bump the watermark on logout |
| **A vet review is one-directional** | The owner reviews the vet |
| **Completing a visit requires a summary** | There is no status button for `completed` |
| **Ops moves of an order check authority before legality** | The opposite of bookings and appointments, on purpose |
| **Marking notifications read takes the ids that were shown** | N7. `{}` is a 400, never "all" |
| **The demo provider sells Leash Plus** | Deliberate (STATUS §3-M7). It settles through the same reconciler as the webhook; do not "fix" it back to the reference's 503 |
| **C14 warns on bookings and vet appointments** | Owner, 2026-10-10 and 2026-10-17. UI only |
| **Only `TransferPetAsync` moves a pet's owner** | And it moves `ownedSince` in the same statement. Never add an owner field to the pet PATCH |
| **Reversing an adoption does not refund** | As the reference. Rejecting or withdrawing an *approved* application does |

---

## 5. What is still between here and a release

Every module is built and release hardening is done (STATUS §3-H): CI, no
vulnerable packages, endpoint suites for every module, a split bundle, a
two-site publish script, and the deploy README covering payments settings and
multiple instances. What remains is operational: run the redeploy (§3), watch
CI's first run, and — before real money — configure Stripe and Resend
(`deploy/README.md` §4). `NEXT_PROMPT.md` is the runbook.

---

## 6. Traps in this codebase that cost real time

`ARCHITECTURE.md` §9 has the standing list. New in the parity pass:

- **The reference serves files from `public/`.** Product art lives at
  `/products/*.svg`; `web/public/products/` was missing until this pass, so
  every store image had been broken since M6. Anything else a ported screen
  references by absolute path needs the same copy.
- **Many root files are CRLF.** Multi-line find-and-replace that assumes `\n`
  silently matches nothing. Normalise, edit, and write back with the original
  ending.
- **Next.js scrolled to the top on navigation; React Router does not** unless
  `ScrollRestoration` is mounted (it is now, in `App.tsx`).
- **`GET /users?ids=` is public now** (the owner's call); the unfiltered
  `GET /users` is not — it still needs a session and a Development host.
- **A new column on a positionally-seeded table goes at the end.** The dev seed
  is `INSERT … VALUES (…)` with no column list, so a column appended by a change
  script needs its value appended to every seed row (as 003 did) — or it takes
  the default.
- **Reference shapes are flat, ours are nested.** `caretaker.id` is
  `caretaker.profile.id`, `vet.userId` is `vet.user.id`. A port that compiles
  can still be wrong where the reference used a field both shapes share.

New in M6:

- **Event ordering needs a tie-break that is not the id.** Ids are random
  UUIDs. Anything that writes several rows with one timestamp — the fulfilment
  job catching up, checkout placing and paying in one millisecond — sorts
  randomly unless something else breaks the tie. `OrderLifecycle.Timeline`
  uses lifecycle position. The reference never hit this because its cuids were
  time-ordered; anything ported from it that relied on id order has the same
  latent bug.
- **A no-op is a valid outcome of a concurrent move.** The second of two
  identical moves may read the already-moved status and succeed as a no-op
  rather than fail. Test "applied exactly once", not "one caller errors".
- **FluentValidation does not stop at a failed `NotNull()`** by default. A
  `.Must(...)` after it receives the null. Use `.Cascade(CascadeMode.Stop)`.
- **The fulfilment job is off under `LeashApp`** (`Fulfilment__Enabled=false`).
  Left on, it would start moving seeded orders thirty seconds into a long test
  run. In development it is on, so a local `petapp_dev` will see o3 advance to
  delivered on the first hourly tick — that is it working.
- **`petapp_dev` now has smoke-test orders in it** from the HTTP walks below.
  Re-seed it if a clean demo matters.


New in M10:

- **Staff accounts don't have the demo password.** `AdoptionEndpointTests`
  copies the demo hash onto u23 as `AdminEndpointTests` does; forgetting it
  shows up as a 401 at sign-in, not at the endpoint under test.
- **Two concurrent completions both pass the preconditions.** They are reads
  outside the transaction. Only the conditional `UPDATE pets … WHERE "ownerId"
  = @from` decides, and the loser rolls back everything after it, notices
  included. Keep anything new that must happen once *after* that statement.
- **A forced completion cancels bookings and appointments as the shelter**,
  through `IBookingService`/`IAppointmentService`. That works because the
  shelter is the owner of record on them; an engagement booked by somebody
  else would be refused, and the completion with it.
- **The directory search returns available listings only, for everyone** —
  including the shelter reading its own. The dashboard's counts come from it.

New in M9:

- **Admin authority is checked in the service, not the controller.** A new
  admin endpoint gets its check by calling an `IAdmin*Service` method; do not
  add a role attribute to the controller and assume that is enough.
- **Anything that can remove an admin takes `LockActiveAdminsAsync` first**, and
  re-reads the caller's own authority under that lock.
- **Session issue times are in the `iat_ms` claim.** The cookie's `IssuedUtc`
  and a JWT's `iat` are whole seconds; the watermark is milliseconds.
- **The suite signs staff in by copying the demo password's hash** onto
  u21–u23 (`AdminEndpointTests`); the real `STAFF_PASSWORD` is only in `.env.local`.

New in M7:

- **`SubscriptionStatuses` exists in both our enums and Stripe.net.** Files that
  `using Stripe;` alias ours (`using SubscriptionStatuses = Leash.Core.Models.Enums.SubscriptionStatuses;`).
- **Webhook fixtures are real Stripe JSON.** `StripeEvents.Json` in
  `WebhookTests.cs` builds them and Stripe.net parses them; every object needs
  its `"object"` field (`"payment_intent"`, `"charge"`, …) or it will not
  deserialise into the typed class the handler switches on.
- **Test event timestamps are in 2027** (`created: 1_800_000_000`). A payment
  touched by one has a `lastEventAt` in the future, so a later sync (event time =
  now) is refused as stale. Harmless in the suite; remember it when debugging.
- **`LeashApp(cs, webhookSecret)` sets the secret through an environment
  variable**, and every `LeashApp` resets it — a secret left behind would open
  the webhook for the next test.
- **`CoreHost(cs, configure)`** replaces registrations after `AddLeashCore`;
  that is how `FakeStripe` and `FakeSubscriptions` get in.

New in M8:

- **Notify inside the transaction you already have.** `INotifier.NotifyAsync`
  takes the caller's scope; pass it. Without one it opens its own and swallows
  failures — right for a caller with no transaction, wrong for a status
  machine, where a crash between two commits loses the notice.
- **Anything listed "newest first" needs a tie-break that is not the id.**
  `notifications.seq` exists for that. Same trap as the order timeline.
- **The test `RecordingMailer` is shared state.** Its `Sent` is a snapshot and
  `FailWith` simulates an outage; the outbox tests drain from two tasks at once.
- **The outbox drain is off under `LeashApp`** (`Notifications__Outbox__Enabled=false`).
  Endpoint tests that need email should drive `INotificationOutbox` at the
  service level, as `NotificationServiceTests` does.
- **`STAFF_PASSWORD` is in the root `.env.local`** (gitignored). The staff
  accounts u21–u23 use it; read it from there for a walk, never print it.

---

## 7. What was checked by hand

- **M10** (2026-10-18, headless Chrome against `petapp_dev`): a visitor browsed
  `/adopt` (2 waiting; "good with cats" → 1, in the URL), an animal and a
  shelter page. Maya applied for Pepper; Austin Pets Alive started a review and
  approved her (listing → pending); Maya paid $25 (ledger `paid`); the shelter
  saw "Fee paid" and completed — Pepper became Maya's, Sofia's rival
  application was closed, and Maya opened Pepper's record from the
  application page. Tom paid $150 for Juniper, who was in a live foster
  booking; Hill Country pressed Complete, was shown the confirm, accepted, and
  the booking was cancelled through its machine. Hill Country edited its
  profile. Support staff reversed Pepper's adoption over the API; a shelter
  trying the same got 403; Maya's bell showed the reversal. No console errors;
  the only failed calls were the expected 409 and 403. **`petapp_dev`'s adoption
  rows, the two pets and the shelter profiles were restored to the seed
  afterwards**; the notifications from the walk remain.

- **M9** (2026-10-17, headless Chrome against `petapp_dev`): Tom suspended and
  reactivated Daniel (his open session 200 → 401), verified a professional,
  refunded $5.00 of Maya's o1 (her order: `partially_refunded`); Priya read the
  audit log and set a maintenance banner Maya then saw; Rosa saw Overview and
  Fulfilment only; Maya saw "Staff only". **This mutated `petapp_dev`**: o1 is
  partially refunded, one professional is verified, and the audit log has rows.

- **M7** (2026-10-17, headless Chrome against `petapp_dev`, API with a local
  webhook secret): Maya joined Leash Plus on the demo provider → free shipping in
  quote and cart, a vet appointment at $68 against the clinic's $85, a
  caretaker booking 3 hours out accepted, the C14 warning dismissed then
  confirmed, cancel → resume. A signed `invoice.paid` posted twice: one ledger
  row, `processed, attempts 1`. **This mutated `petapp_dev`**: Maya is a Leash
  Plus member now, with one more appointment and a cancelled booking.

- **M8** (2026-10-17, headless Chrome against `petapp_dev`): Liam accepted b1
  from the booking page → Maya's bell "1 unread" → the panel showed "Your
  booking was accepted", the count cleared, the item linked to `/booking/b1`.
  Maya bought dental chews; Rosa (ops) walked the order to delivered from the
  console → Maya's bell "3 unread", newest first. The API log shows the outbox
  sending all four emails. No console errors, no failed API calls. **This
  mutated `petapp_dev`**: b1 is accepted and there is one more delivered order.

- **Parity pass:** a headless Chrome walk (Playwright from the root
  `node_modules`, the system Chrome) of every screen as signed out, maya.chen,
  liam.novak and naomi.ruiz — no console errors, no failed API calls except the
  expected signed-out `401 /me`; every retired URL redirected. The product page
  checked against the quote: Biscuit refused the Rx diet, Luna's prescription
  recognised with expiry and refills, quantity 4 against 3 refills refused, and
  "Contains chicken, which Luna reacts to". **Nothing was mutated** — no
  booking accepted, no visit completed, no order placed — so the
  summary-completes-the-visit path is covered by the API suite, not by a click.

Over HTTP, earlier:


Because neither M5 nor M6 has an endpoint suite yet (STATUS §4), each was walked
with curl against a running API. Recorded so the endpoint tests know what to
pin:

- **M5:** guards (401 on every private route, 200 on the three public ones),
  owner confirming → 403, illegal skip → 409 with `appointmentId` merged,
  owner writing the visit summary → 403, records stamped with the access check's
  vet id, a body `appointmentId` overwritten, the prescription visible in the
  pet's record, vet reviewing the client → 403, not-yours → 404.
- **M6:** anonymous quote → 401, Maya ordering Luna's Rx food → 403 (S9), Rx
  with no pet → 409 with `quote` beside `error`, a body claiming
  `unitPriceCents: 1, totalCents: 1` charged **2005**, Priya buying Luna's Rx
  food → 201, a customer PATCHing status → 403, someone else's order → 404.
- **Landing page:** the hero's city picker producing nearest-first results with
  distances, the featured strip returning the top four, a future `startDate`
  emptying the list.

---

## 8. The rule that governs everything else

From `AGENTS.md`:

> **The reference implementation at the repo root is the answer to "how should
> this behave?"** When behaviour is unclear, `lib/server/<domain>.ts` is
> authoritative — **do not guess**. Read it; never run it, never edit it.

It is also wrong in places, and the spec says where. M6 closed the worst of
them — the missing `OwnsPet` on `POST /orders`, REQUIREMENTS S9 — and the
landing page fixed a search bar whose location box filtered nothing. Where the
spec and the reference disagree, the spec wins.
