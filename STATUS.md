# Leash — Status

Where the build is, and what to pick up next.

Last updated: **2026-12-22**, deploying to a Linux host (§3-DEP, branch `deployment`): a release bundle, server scripts, an nginx site and a systemd unit for the client's netcup VPS, with the SPA and the API on one https origin. The runbook is `deploy/README.md`. The API now takes `X-Forwarded-Proto` from trusted proxies, so the session cookie is `Secure` behind nginx. **Live since 2026-12-22 at https://v2202612486280584006.luckysrv.de**, with demo data, from `8b7e065`. Before it, **2026-12-09**, validation owned by the API, phase 3 (§3-VAL3). The web no longer copies any server rule. Forms show the server's message under the field. Multi-step forms ask the server before moving on (lead time, open hours, address). Every lifecycle button reads `actions`. `lib/cancellation.ts`, `lib/booking-priority.ts`, `canCustomerCancel`, `stayProblem` and `hoursProblem` are gone. The API's email rule is now as strict as the web's was. Before it, the same day, phase 2 (§3-VAL2): bookings, appointments, orders, adoption applications and pets now carry `actions` — what the caller may do next, with the 409 code a refused action would get and the late-cancellation warning now decided on the server — and any write can be checked without saving (`X-Leash-Validate-Only: true`; bookings and appointments run their database rules too). Before it, **2026-12-08**, phase 1 (§3-VAL): every 400 issue and every 409 now carries a machine-readable `code` (and the numbers behind the rule), a wrong JSON type names its field, the pet rules follow the web form (breed and photo required, 1–400 whole pounds), and `GET /config` plus the OpenAPI document publish the rules, so the mobile app need not copy them; phase 3 is §3-VAL3. Before it, **2026-12-06**, the signed-in sidebar (§3-NAV): every signed-in page — the dashboard, account pages, orders and the admin console — now sits beside one sidebar built from `web/src/lib/nav.ts`, grouped by role, with the admin console in five groups instead of 15 flat tabs; a drawer on phones. Before it, GDPR Phase 7 — walk, load test and sign-off: every GDPR endpoint walked by role as a test (nine kinds of caller), the nine callers walked in the browser at 1280 and 390 px (854 checks), export and erasure run on a 1.8 GB load database with three very large histories, three fixes from it (erasure batches on the partitioned logs, profile look-ups, and `015`'s two indexes), and the sign-off report `docs/gdpr-signoff.md`. **Production sign-off is not met**: 11 of the 19 acceptance lines are true in the software; the rest wait on the host (U1), the lawyer, the accountant and two drills on staging (§3-GDPR). Phase 6 before it — security, transfers and breach readiness: every admin screen that shows a person's data now writes a staff access record (who, which screen, every account shown, when; append-only, 6 years, admins only, and shown on each user page), the processor and transfer register (`docs/processors.md`), the breach runbook with its templates and drill (`docs/breach-runbook.md`), the staff data-handling policy, an EU hosting checklist and server-log settings in `deploy/README.md`, and the privacy-by-design checklist in ARCHITECTURE; the drill and the owner's answers (U1–U3, U5, U8, U9) wait on people (§3-GDPR). Phase 2 before it — notices, acceptances and consents: versioned terms, privacy notice and cookie policy (all drafts marked DRAFT — PENDING LEGAL REVIEW, published from Admin → Legal), the exact version each person accepted or was shown recorded at signup, Google sign-up and guest booking with an age box, a one-time prompt when a version changes, new bookings and orders held until new terms are accepted, and consent records ready but not offered (§3-GDPR). Phase 5 before it — retention: a job that keeps every kind of personal data only for its period (the activity log no longer forever, D7), unclaimed guests and unused accounts erased, and a deleted-accounts register that stops a restored backup bringing an erased person back (§3-GDPR). Phase 4 before it — the privacy rights: "Your data" (a copy and a portable file, built at download and never stored), email change with a confirm link, and the staff privacy register with deadlines, restriction and objection (§3-GDPR); Phase 3 (erasure), Phases 0 (the personal data map) and 1 (third-party leaks) before it, and the admin monitoring dashboard (§3-MON) before that. **Every module in the plan is built, and every GDPR phase**; the GDPR sign-off (the owner's answers U1–U9, the lawyer's and accountant's, the restore and breach drills on staging — `docs/gdpr-signoff.md`) and deploying remain — see §4 and `NEXT_PROMPT.md`.

- `REQUIREMENTS.md` — what to build
- `BUILD_PLAN.md` — when, and the decisions
- `ARCHITECTURE.md` — **how. Read this before writing code.**
- this file — what is done, what is next

---

## 1. Milestones

| | Module | State |
|---|---|---|
| **M0** | Foundation | ✅ Done |
| **M1** | Identity & authentication | ✅ Done |
| **M2** | Authorization core ★ | ✅ Done — all nine predicates, 35 tests |
| **M3** | Pets & health records | ✅ Done — 8 endpoints, 94 tests |
| **M4** | Caretakers & bookings | ✅ Done — 13 endpoints, 114 tests |
| **M5** | Vets & appointments | ✅ Done — 12 endpoints, 103 tests |
| — | Week-4 checkpoint & first deploy | ⏭ **Skipped** by the owner, 2026-10-09. See §5 and §4 |
| — | Landing page | ✅ Done — the reference's `app/page.tsx`, ported |
| **M6** | Store & orders | ✅ Done — 10 endpoints, 116 tests, a fulfilment job |
| — | **UI parity pass** | ✅ Done — every M1–M6 screen ported from the reference; 34 components added. See §3-0 |
| **M8** | Notifications | ✅ Done — 2 endpoints, an outbox and its drain, the bell; 45 tests. See §3-M8 |
| **M7** | Payments & membership | ✅ Done — 7 endpoints, the ledger, Stripe + demo providers, the webhook; 148 tests. See §3-M7 |
| **M9** | Admin console | ✅ Done — 14 endpoints, 8 screens, the audit log; 108 tests. See §3-M9 |
| — | Release hardening | ✅ Done — CI, a vulnerability gate, M5/M6 endpoint suites, code splitting, the two-site publish script. **The redeploy itself needs an elevated shell** — see §3-H |
| **M10** | Adoption | ✅ Done — 16 endpoints, 5 screens and the shelter dashboard; 81 tests, including the full port of `adoption-transfer`. See §3-M10 |
| — | **Dashboards** (client, 2026-11-08) | ✅ Vet, caretaker and owner done — stats cards, an interactive calendar, the upcoming list, vet rescheduling; 4 endpoints, 66 tests. **Shelter not started.** See §3-D |
| — | **Publishing availability** (2026-11-08) | ✅ An editor on the vet and caretaker profile pages; the booking calendar is a real month calendar; vet booking times fixed to the owner’s zone; 14 tests. See §3-AV |
| — | **Guest booking** (2026-11-08) | ✅ Book a caretaker or vet without an account; claim it with an emailed set-password link; every booking now checked against the published calendar on the server; 3 endpoints, 100 tests. See §3-G |
| — | **Admin monitoring** (client, 2026-11-28) | ✅ **Done (Phases 0–5)**: schemas `006`, `007` and `008`, the partition and retention job, the trusted-proxy IP fix; the request log, the Monitoring page and the API requests page; the error log and the Errors tab; the activity log in every service's transaction, the Activity tab and the user timeline; the booking and money leaderboards and tiles; 10 endpoints; load-tested on 10M requests and 2M actions (every list read under 150 ms but one corner case at 342 ms; every chart the page offers under 300 ms). See §3-MON |
| — | **GDPR** (client, 2026-11-28 plan) | 🟡 **All 8 phases built (0–7, 2026-12-06); production sign-off not met** — 11 of 19 acceptance lines true, the rest wait on the host, the lawyer, the accountant and two drills (`docs/gdpr-signoff.md`; the client-facing summary with the questions to ask is `docs/client/Leash-GDPR-changes-and-open-questions.pdf`, and the three-page meeting brief `docs/client/Leash-GDPR-brief.pdf`): `PersonalDataMap` (575 columns, 17 external locations) with tests that fail the build on an unmapped column or integration, `docs/personal-data.md` and `docs/dpia-screening.md`; no third-party fonts, photos or user image links, Stripe.js on the card step only, mailer locked down, tokens out of URLs, CSP; **erasure** — self-service and admin deletion through one resumable, verified job, tested on an everything account and 70,000 activity rows; **the privacy rights** — a copy and a portable file from the account, email change, the staff register with deadlines; **retention** and the deleted-accounts register; **notices and acceptances** — versioned legal documents, acceptance and acknowledgement records, the update prompt, consents; **staff access records**, the processor register, the breach runbook and the staff policy. Phase 7 (the walk and sign-off) next; the breach drill and the owner's answers pending. See §3-GDPR |
| — | **Signed-in sidebar** (2026-12-06) | ✅ One sidebar for every signed-in page, by role, docked left and collapsible, the page filling the window; the admin console grouped; a drawer below `lg`. Walked for nine kinds of user at 1280 and 390 px, and 1920 (687 checks). Dashboards unchanged (option A). See §3-NAV |

**M0 → M1 → M2 are strictly sequential, and M2 comes before anything that
touches data.**

---

## 2. What exists

### Environment (verified on this machine)

| | |
|---|---|
| .NET SDK | 10.0.401 |
| PostgreSQL | 18.6, service running on 5432 |
| Node | installed; `web/` builds |
| Databases | `petapp_dev` (seeded), `petapp_test` (rebuilt by the suite) |
| psql / pg_dump | `C:\Program Files\PostgreSQL\18\bin` — **not on PATH by default** |

```bash
# run it
cd API/src/Leash.Api && dotnet run --launch-profile http   # :5001 + Swagger
cd web && npm run dev                                      # :5173, calls the API on :5001 (public/config.js)

# check it
cd API && dotnet test        # 889 passing, ~5m
cd web && npm run build && npx oxlint src
./db/verify.sh               # ✓ IDENTICAL
```

Demo logins: any seeded marketplace account with `leashdemo123` —
`maya.chen@example.com` (owner), `liam.novak@example.com` (caretaker),
`naomi.ruiz@example.com` (vet). In development the "Dev" switcher, bottom left,
changes account in one click. Staff accounts use `STAFF_PASSWORD`, not the
demo password.

### Database

37 tables (six change scripts since the bootstrap). 29 from the original schema (32 minus the three assistant tables),
plus `schema_version`, `refresh_tokens` and `notification_outbox`, and the five monitoring tables of 006 — two of
them partitioned, each with a `_default` partition (their dated partitions are made at run time, §3-MON).

| Script | What |
|---|---|
| `db/petapp.sql` | **The master.** pg_dump-generated, hand-headed. Running it on an empty database gives a complete current schema |
| `db/_bootstrap/001_from_prisma.sql` | Historical: the schema as Prisma emitted it |
| `db/_bootstrap/002_cents_and_timestamps.sql` | Historical: money → integer cents, ISO text → `timestamptz` |
| `db/changes/001_sessions_valid_from_timestamptz.sql` | `users."sessionsValidFrom"` text → `timestamptz`. The bootstrap regex missed it (ends in "From", not "At") |
| `db/changes/002_refresh_tokens.sql` | The `refresh_tokens` table for mobile auth |
| `db/changes/003_vet_clinic_phone.sql` | `vet_profiles."clinicPhone"` — the practice's public line. Empty by default, deliberately not backfilled from `users.phone` |
| `db/changes/004_notification_outbox.sql` | `notification_outbox` (one row per out-of-band channel per notification, claimed under a lease) and `notifications.seq`, an identity tie-break for "newest first". Applied to `petapp_dev` and `leash_review` |
| `db/changes/005_audit_log_seq.sql` | `admin_audit_log.seq`, an identity tie-break for the newest-first log, plus an index on `("createdAt" DESC, seq DESC)`. Applied to `petapp_dev` and `leash_review` |
| `db/changes/006_monitoring.sql` | The admin monitoring tables (§3-MON): `activity_events` (by month) and `api_requests` (by day), partitioned with a `_default` partition each; `error_groups`, `error_events`, `api_stats_hourly`; `leash_ensure_partition()`, `leash_add_counts()`. Applied to `petapp_dev` and `leash_review` |
| `db/changes/007_created_at_indexes.sql` | Indexes on `"createdAt"` for `bookings`, `vet_appointments` and `payments`, for the monitoring Overview's time-windowed business figures (§3-MON, Phase 4; measured in the script's header). Applied to `petapp_dev` and `leash_review` |
| `db/changes/008_monitoring_filter_indexes.sql` | Indexes for the monitoring logs' filters (§3-MON, Phase 5; measured in the script's header): `api_requests` by route (carrying method and status), by method and by duration; `activity_events` by acting role; `api_stats_hourly` by source. Applied to `petapp_dev` and `leash_review` |
| `db/changes/009`–`012` | GDPR Phases 1, 3, 4, 5 (own images, erasure, privacy requests, retention) — see §3-GDPR. Applied to `petapp_dev` |
| `db/changes/013_legal.sql` | GDPR Phase 2: `legal_documents` (published rows frozen by a trigger), `terms_acceptances`, `notice_acknowledgements`, `consents`. Applied to `petapp_dev`; **not yet to `leash_review`** |
| `db/changes/014_staff_access.sql` | GDPR Phase 6: `staff_access_log` (append-only by trigger: no update, no delete before 6 years). Applied to `petapp_dev`; **not yet to `leash_review`** |
| `db/changes/015_privacy_lookup_indexes.sql` | GDPR Phase 7: indexes on `messages."fromUserId"` and `reviews."fromUserId"`, for a person's copy and erasure (measured in the script's header). Applied to `petapp_dev`; **not yet to `leash_review`** |
| `db/reference/R001_*.sql` | Plans, settings, catalogue — every environment |
| `db/devseed/D001_*.sql` | 25 users, 12 pets, bookings, orders — **dev/test only** |
| `db/devseed/D002_legal_documents.sql` | Version 1 of the terms, privacy notice and cookie policy (pending legal review) and every seeded account's acceptance — **dev/test only**, generated by `legal-seed.mjs` from `docs/legal/` |

### API — `Leash.Api` + `Leash.Core`

Endpoints live (all under `/api/v1`):

```
POST   /auth/signup              POST /auth/login          POST /auth/logout
POST   /auth/verify-email        POST /auth/resend-verification
POST   /auth/forgot-password     POST /auth/reset-password
POST   /auth/refresh             GET  /auth/google         GET /auth/google/complete
POST   /auth/set-password                                  → a guest's first password (§3-G)
POST   /guest/bookings           POST /guest/appointments  → public, rate-limited (§3-G)
GET    /me                       GET  /config
GET    /users   /users/{id}      PATCH /users/{id}
GET    /brands

GET    /pets                     GET  /pets?ids=a,b,c      POST /pets
GET    /pets/{id}                PATCH /pets/{id}          DELETE /pets/{id}
GET    /pets/{id}/appointments   GET  /pets/{id}/recommendations
GET    /pets/{id}/medical-records
POST   /pets/{id}/medical-records
DELETE /medical-records/{id}

GET    /caretakers/search        GET  /caretakers/{id}
GET    /caretakers/{id}/bookings
GET    /users/{id}/caretaker-profile    PATCH /users/{id}/caretaker-profile
GET    /users/{id}/reviews
GET    /bookings                 POST /bookings           GET /bookings/{id}
PATCH  /bookings/{id}/status
GET    /bookings/{id}/messages   POST /bookings/{id}/messages
POST   /bookings/{id}/messages/read
GET    /bookings/{id}/reviews    POST /bookings/{id}/reviews

GET    /vets/search              GET  /vets/{id}
GET    /vets/{id}/appointments
GET    /users/{id}/vet-profile          PATCH /users/{id}/vet-profile
GET    /appointments             POST /appointments       GET /appointments/{id}
PATCH  /appointments/{id}/status POST /appointments/{id}/reschedule   → the vet only (§3-D)
POST   /appointments/{id}/visit-summary
GET    /appointments/{id}/reviews   POST /appointments/{id}/reviews

GET    /products                 GET  /products/{slug}
POST   /orders/quote
GET    /orders                   POST /orders             GET /orders/{id}
POST   /orders/{id}/cancel       POST /orders/{id}/payment/sync
PATCH  /orders/{id}/status                                 → ops
GET    /ops/orders                                         → ops

GET    /notifications             POST /notifications      { ids } — marks exactly those

GET    /vets/{id}/stats          GET /caretakers/{id}/stats   GET /me/stats   → the dashboards' cards (§3-D)
       the four schedule lists also take ?from=&to=&status= — a calendar window, soonest first

GET    /membership               POST /membership/checkout
POST   /membership/cancel        POST /membership/resume
POST   /membership/portal        POST /membership/sync
POST   /webhooks/stripe                                    → unauthenticated; the signature is the gate

GET    /admin/stats                                        → any staff
GET    /admin/users   /admin/users/{id}    PATCH /admin/users/{id}    DELETE /admin/users/{id}   → support (staff roles, delete: admin)
GET    /admin/professionals      PATCH /admin/professionals/{id}        → support
GET    /admin/payments           POST  /admin/payments/{id}/refund     → finance
GET    /admin/subscriptions      PATCH /admin/subscriptions/{id}        → finance
GET    /admin/audit              GET /admin/settings   PATCH /admin/settings   → admin
GET    /admin/monitoring/requests   /api-series   /api-routes             → admin (§3-MON)
GET    /admin/monitoring/errors   /errors/{fingerprint}   PATCH /errors/{fingerprint}   → admin (§3-MON)
POST   /client-errors                                      → public, rate-limited: the SPA's crash reports (§3-MON)
```

Plus two background jobs in `Leash.Api/Jobs/`: `FulfilmentWorker` — hourly by
default, `Fulfilment:Enabled` / `Fulfilment:IntervalMinutes`, one instance only —
and `NotificationOutboxWorker` — every 15 s, `Notifications:Outbox:Enabled` /
`Notifications:Outbox:IntervalSeconds`, safe on every instance.

Services and repositories in `Leash.Core`, all behind interfaces, all registered
in `AddLeashCore`:

| Service | Repository |
|---|---|
| `IAuthService` | `IUserRepository` |
| `IUserService` | `IVerificationTokenRepository` |
| `IEmailFlowService` | `IRefreshTokenRepository` |
| `ITokenService` | `IRateLimitRepository` |
| `ISessionValidator` | `ISettingsRepository` |
| `IAccessService` ★ | `ICatalogRepository` |
| `IRateLimitService`, `ISettingsService`, `ICatalogService` | `IAccessRepository` ★ |
| `IPetService` | `IPetRepository` |
| `IMedicalRecordService` | `IMedicalRecordRepository`, `IAppointmentRepository` |
| `ICaretakerService` | `ICaretakerRepository` |
| `IBookingService` | `IBookingRepository` |
| `IVetService` | `IVetRepository` |
| `IAppointmentService` | |
| `IOrderService`, `IOrderLifecycle`, `IFulfilmentService` | `IOrderRepository`, `IPaymentRepository` |
| `IMessageService`, `IReviewService`, `IReputationService` | `IMessageRepository`, `IReviewRepository` |
| `INotifier` (status machines only), `INotificationService`, `INotificationOutbox` | `INotificationRepository` |
| `INotificationChannel` — `EmailChannel`, `PushChannel` (disabled) | |
| `IPaymentLedger`, `IEntitlementService`, `ISubscriptionReconciler`, `IMembershipService` | `IPaymentRepository` (payments + refunds), `ISubscriptionRepository` |
| `IWebhookEventStore`, `IStripeWebhookHandler`, `IStripeWebhookIntake` | `IWebhookEventRepository` |
| `IPaymentProvider`, `ISubscriptionProvider` — demo or Stripe, chosen by `Payments:Provider` | |
| `IAdminUserService`, `IAdminProfessionalService`, `IAdminFinanceService`, `IAdminConsoleService`, `IAuditLog`, `StaffGate` | `IAdminRepository`, `IAuditRepository` |
| `IDashboardService` (the cards, §3-D) | `IDashboardRepository` (read-only aggregates) |

Cross-cutting, settled and inherited by every later module:

- **Error envelope** — `Http/ApiResults.cs`
- **Timestamp format** — `Json/IsoDateTimeConverter.cs`
- **Validation** — global `Filters/ValidationActionFilter.cs`
- **Transactions** — `Persistence/UnitOfWork.cs`
- **Dapper type mapping** — `Persistence/DapperSetup.cs`
- **Rate limiting** — DB-backed sliding window
- **Dual auth** — cookie + rotating JWT pair, chosen per request

### web

The route tree is the reference project's `app/` directory, path for path
(`web/src/routes.tsx`). Every screen below is a port of the reference screen.

```
/                    the landing page — hero search (city picker), pillars, featured caretakers
/login  /signup  /forgot-password  /reset-password  /verify-email
/onboarding          role selection                       [guarded]
/dashboard           one role-aware page: owner · caretaker · vet · shelter (role switch in the sidebar)  [guarded]
/dashboard/pets/new  add a pet                            [guarded]
/dashboard/pets/:id  Details / Health record tabs          [guarded]
/dashboard/caretaker-profile   the caretaker's listing    [guarded]
/dashboard/vet-profile         the clinic's listing       [guarded]
/dashboard/orders    the ops fulfilment queue             [guarded; ops in the API]
/search              caretaker search, filter rail, cursor "Show more"
/caretaker/:id       profile hero, rates, availability, reviews
/booking/new         three-step request                   [guarded]
/booking/:id         status, parties, thread, reviews     [guarded]
/vets                vet search
/vets/:id            clinic profile
/vets/book           three-step visit request             [guarded]
/appointments/:id    status, patient, visit summary, review  [guarded]
/store  /store/:slug  /store/cart
/store/checkout  /store/orders  /store/orders/:id         [guarded]
/pet-health  /support                                     content pages
/adopt               the adoption directory, longest-waiting first
/adopt/:id           an animal, and the application form
/adoptions/:id       an application: progress, the fee, withdraw
/shelters/:id        a shelter's public page
/dashboard/shelter-profile     the shelter's own profile  [guarded]
/plus  /account/membership     Leash Plus (M7)
/dashboard/admin/*  the staff console (M9)               [guarded; roles in the API]
/dashboard/admin/monitoring  /monitoring/requests  monitoring: charts, the request log  [admin only, §3-MON]
/dashboard/admin/monitoring/errors  /errors/:fingerprint  the Errors tab           [admin only, §3-MON]
```

Retired URLs redirect, carrying their query string: `/dashboard/pets`,
`/dashboard/bookings`, `/dashboard/appointments` → `/dashboard`; `/vet/:id` →
`/vets/:id`; `/appointment/new` → `/vets/book`; `/appointment/:id` →
`/appointments/:id` (`components/Moved.tsx`).

Shell, design system (`components/ui/`), session store, API client layer and the
route guard are all in place. `web/src/types/index.ts` is the reference
project's file, copied, with `PublicConfig.googleEnabled` added.

### Tests — 1643 passing

| File | Covers |
|---|---|
| `BusinessMonitoringTests` | The Overview's business figures (§3-MON, Phase 4) against a hand-worked fixture: booked = created in the window, declined and cancelled out by default and in with the toggle, ties by name; vets and caretakers booked; **earned = completed work at its recorded price**, the toggle never adding uncompleted work; **spent = payments through Leash net of refunds (a failed one counts nothing, a refunded one nets to zero) stacked on completed care settled offline**; the tiles against the span before; top ten; an empty window; admin only (support + finance, ops and a customer refused) |
| `BusinessEndpointTests` | Over HTTP: 401 and 403 (support + finance, ops, customer), the seeded year in the page's shape (cents as integers, boards ordered, each spender's parts summing to the total), 400 for a window over 400 days or ending before it starts |
| `ActivityLogTests` | The activity log's write side (§3-MON, Phase 3): a row commits with its action and **rolls back with it**; no row outside a transaction; the caller's address, source and request id stamped, none outside a request; **a system action never carries the address of the request it ran in**; an unparseable address dropped rather than failing the action; account-level actions take the account's role (owner, caretaker, vet, shelter, staff); a subject who is the actor not recorded; literals cannot become placeholders; **names filled in when read**, so deleting an account takes its name out; **deletion clears the address on every row the account is in, as actor or subject**, keeping the rows and their metadata; audited actions mirrored as `admin.*` without staff free text or emails; an unknown audit action writing nothing; **a staff refund audited in the refund row's own transaction**: a failed activity or audit write leaves no refund and never calls the provider, a retry then succeeds, and a refund the provider refuses is still on record |
| `ActivityCoverageTests` | **Every POST, PATCH, PUT and DELETE on every controller**, found by reflection, either records named activity or is a listed exception with its reason; the lists name only real endpoints, once; every catalogue action is recorded somewhere; the catalogue is consistent |
| `ActivityEndpointTests` | Journeys over HTTP with their rows asserted (actor, capacity, subject, target, metadata): a booking request → accept → start → complete → message → review, and an owner's cancel; a visit request → confirm → reschedule → start → summary (nothing clinical stored); sign-up, verify, sign-out, sign-in, reset (a refused login and a second sign-out record nothing); a guest booking and the guest claiming the account; pets, health records, account details (field names, never values), a caretaker profile and a published calendar (days opened, closed, open); orders (placed, cancelled, an ops move) and membership (started by the system, cancelled, resumed); an adoption from application to reversal. Reads: admin only (support + finance, ops and a customer 403, anonymous 401, the user page's query included), the catalogue, names filled in, **the user filter paging through actor and subject rows once each**, every filter combined with it and with 7-row pages, the window, 400 per bad filter |
| `TelemetryMaintenanceTests` | The monitoring tables' job (§3-MON): request days and activity months made ahead and only once (a leap day included), whole UTC days and months, stray default-partition rows moved in with their ids, request days dropped only once wholly past retention (the straddling day, the default, a hand-attached partition and activity all kept), batched retention of errors, groups, hourly rows and stray requests, retention from configuration, two runs at once, the histogram sum |
| `ErrorLogTests` | The error log's write side (§3-MON, Phase 2): one fingerprint for one bug across ids, line numbers and async state-machine numbers, framework frames skipped, a different type/route/frame a different problem; a browser problem the same across builds (bundle hash) and browsers (Chrome/Firefox stacks); the message deciding only without a stack; the title; scrubbing emails, bearer tokens, JWTs, named secrets and long keys, and cutting long text; a flush writing occurrences and one group per problem with first/last seen and the latest title; **nothing secret stored anywhere**; a resolved problem reopening only after its resolution; an ignored one counting quietly; a full queue dropping and counting |
| `PersonalDataCoverageTests` | The GDPR guardrail (§3-GDPR, Phase 0): **every column in the test database's `information_schema` has a rule in `PersonalDataMap`** (partitions excluded), no rule names a missing column, one rule per location, each shape fits its column's type, free text flagged, no credential or hash exportable, rules consistent (personal data has an erasure answer; portability only on contract or consent), only the plan's purposes and decisions referenced, Art. 9 / Art. 10 / credentials / confidential business kept distinct, every personal rule provisional; **every integration found in the source** (`Email:*`, `Payments:*`, `Auth:Google:*`, HTTP clients, absolute hosts in API and web, cookies, browser storage, every web dependency) has an external location and none is stale. **Each check has a proof test** that breaks a copy of the map and asserts the check reports exactly that |
| `PersonalDataDocumentTests` | `docs/personal-data.md` equals the map's rendering (`UPDATE_PRIVACY_DOCS=1` rewrites it); it names every column, location, purpose and decision; deterministic, no personal data in it |
| `ThirdPartyLeakTests` | GDPR Phase 1 (§3-GDPR): **the image rule** — our `/photos/<name>.jpg` or empty accepted, 16 other forms refused (other hosts, `//host`, `data:`, `javascript:`, query strings, traversal, thumbs, other types); server-chosen avatars and pet photos are ours; **every photo the app names exists** under `web/public/photos` (thumbs for the picker); **no third-party font or image host** left in the web app, the seed or the API; Stripe imported only from `/pure`; fonts bundled, not linked. Over HTTP: a foreign pet photo refused on create and edit, a foreign avatar refused, ours accepted. In the database: every seeded picture is ours, and **`009_own_images.sql` brings a pre-Phase-1 database into line** (Unsplash → our copy, Google picture → the default headshot by the same hash, typed link → the species photo, snapshots follow the pet). The mailer: Development without a key logs, a key sends, **outside Development no key refuses to start** unless `Email:Provider=none`, a misnamed provider refuses, and the stand-in **never logs the body or its link** |
| `ErasureTests` | GDPR Phase 3 (§3-GDPR): **the everything account** — one person who is owner, caretaker, vet, shelter and applicant at once, with a row in every location — erased and asserted table by table (deleted, scrubbed, blanked, kept), the confirmation email and the `user.erased` row; the other parties' views (the caretaker's list and thread, hidden profiles); **restricted at once** with a window (signed out, hidden, no new bookings, untouched until due); the emailed cancel link (single use, too late once started); the worker erasing when due; **resume after a worker dies mid-step**, a lost lease changing nothing; **every step run twice finds nothing**; **a Stripe or mail outage stays `pending_external`**, then completes; **verification fails a job whose steps lie**, naming places not data; **70,000 activity rows** in bounded batches; wrong password, the recent-sign-in rule, blockers, the admin override with its audited reason, bringing a scheduled job forward, staff cancel; G3 summaries and `010` rewriting old rows. Over HTTP: 202 and the session ended, 403/400/409/401, the anonymous cancel, the console. **Plan coverage**: every rule erasure changes has a step, steps cover only mapped places, every database step has SQL, and every activity line quoting typed words has a version without them |
| `PrivacyTests` | GDPR Phase 4 (§3-GDPR), on the everything account: **the copy** has every section the person has rows in, each row exactly the map's columns, with purposes and retention; **nothing of anyone else's** (no password hash or token, no other person's name, address or IP, not the owner's note on a booking they took; activity reads "Another person…"); **the portable file** only provided sections and portable columns; the HTML loads nothing. Re-authentication (password, or a recent sign-in), the 7-day window, a new download replacing the old, someone else's download not found. Requests staff answer: one open of a kind, withdraw. **The register**: open first, most overdue at the top, counts; the due date from receipt; **one extension with a reason**, emailed; identity before completing; each right's effect (restriction set and lifted, objection upheld for a purpose, refusal with a reason, a copy for someone who wrote in, staff download audited); **an erasure request through the Phase 3 job**, blockers until a reason; the `privacy` role and the audit of every view. **Email change**: the link, a replaced link, cancel, an address taken meanwhile, the old address told without the new one. Over HTTP: 201/202/400/403/404/409/410, `no-store`, the attachment, the anonymous confirm, the console |
| `LegalEndpointTests`, `LegalServiceTests` | GDPR Phase 2 (§3-GDPR): drafts never public, published versions with the pending-review banner; **signup records the exact terms and notice versions, the age and no consent**; an incomplete or stale agreement creates nothing; a guest's acceptance on the guest record; **a new Google account refused without the agreement**; new terms hold new bookings (409 `terms_required`) until accepted while privacy rights still work, both acceptances kept, a repeat writes nothing; corrections not asked again but must say what changed; a new notice acknowledged without blocking; a scheduled version owed by nobody; the age confirmed with new terms when never given; every route refuses anonymous callers; customers, ops and support+finance refused every admin action; **publishing needs an explicit review status, approved needs a reference, and is audited**; **a published row refused by the API and by the database trigger**; drafts from the repository text; who still owes the terms; consents not offered by default, given, withdrawn and given again with the history kept; the age configurable per country, never below 13 |
| `StaffAccessTests` | GDPR Phase 6 (§3-GDPR): **each admin read writes exactly one staff access record** (eleven screens), a list records every account it showed and its row count, a privacy request's view and download, the deletion status, store operations opening someone's order (the owner opening theirs records nothing); **a search box's text is never kept**; refused and not-found reads record nothing; the records by subject and by actor with a cursor; **admins only** (support, ops, a customer 403; signed out 401); **the database refuses an update and a delete inside 6 years**; the retention job at 6 years; records surviving the person's erasure |
| `GdprAuthorizationWalkTests` | GDPR Phase 7 (§3-GDPR): **the authorization walk** — nine kinds of caller (signed out, owner, caretaker, vet, shelter, ops, support + finance, privacy, admin) × every GDPR endpoint (19 staff, 12 self-service, 5 public) over HTTP: without the role exactly 403 (401 signed out), with it never; valid bodies, since the validators answer 400 before any role check; **a guard that fails when a route of the erasure, privacy or legal controllers is not in the walk**; one person's privacy request is 404 through everyone else's download and withdraw |
| `RetentionTests` | GDPR Phase 5 (§3-GDPR): **every rule on both sides of its cut-off**, and a second run straight after changing nothing; every rule reports a count and the run row holds no person; a second instance skips while the first holds the lock; security activity 12 months, the rest 24, IPs 90 days; **whole month partitions dropped** once all of the month is past; audit rows and finished erasures 6 years, answered privacy requests 3; tokens at expiry (refresh + 7 days), notifications 12 months with their queued email; adoption answers blanked 6 months after the decision, the outcome kept; webhook payloads 30 days whatever their status; **unclaimed guests erased through the erasure job** 90 days after their last booking; **an unused account warned at 3 years and erased 30 days later**, not warned twice, spared if it signs in, its email saying why; staff, accounts with something under way and an app still refreshing its token left alone; the register written by the first erasure step with the provider reference until the provider forgets; register expiry, finance ids kept as the id; **the gate finding an account a restore brought back and erasing it again**; the register settings outside Development; coordinates to about a kilometre |
| `RetentionEndpointTests` | `GET /admin/retention`: the privacy role sees the rules, the runs and the register; an owner 403 |
| `RestoreDrillTests` | **The restore drill with the real tools**: `pg_dump`, erase an account, `pg_restore` into a scratch database, the API refuses to start (and names `--reconcile-restore`), the reconcile erases it again, then the API starts. Needs `pg_dump`/`pg_restore` (`LEASH_PG_BIN`, `PATH`, or Program Files) |
| `ExportPlanCoverageTests` | Every column the map exports is returned by some `ExportPlan` section; sections name real exportable columns and never a credential; a portable file has only portable columns of provided sections |
| `WebSecurityPolicyTests` | The frontend's Content-Security-Policy in `web/public/web.config`: each directive exactly (scripts `'self'` + Stripe, styles `'self'` + inline, images `'self'` `data:` `blob:` + Stripe, fonts `'self'`, frames Stripe, `frame-ancestors 'none'`, `object-src 'none'`, `base-uri 'self'`), and no directive for loaded resources allows any host |
| `ErrorMonitoringTests` | The Errors tab's service: admin only (customer and support/finance refused) for list, detail and status; the list last seen first and filtered by status, origin, text and window; paging without gaps; a problem's occurrences newest first and paged, users hit, the user joined; unknown → not found; resolve / reopen / ignore stamped and **audited in the same transaction** with actor and IP; the same status again changing and auditing nothing |
| `ErrorEndpointTests` | Over HTTP: an unhandled exception a 500 **in the envelope** with `requestId` and nothing internal, **recorded exactly once**, against its route template and user, the request log holding the same 500; what an exception says scrubbed; each crash of one bug one problem; an error a background job logs recorded as `job` (a warning is not); a browser crash accepted (202), filed under its page template with the query redacted, with the user when signed in, 400 per bad field, 429 after 30; the Errors routes 401/403 (customer, support/finance), the wire shapes, resolve over PATCH, 404 for an unknown problem, 400 for a bad status or filter |
| `MonitoringServiceTests` | The monitoring reads (§3-MON, Phase 1): admin only (customer, ops, support + finance refused, naming the role); the request log newest first and paged without gaps across shared timestamps, every filter and the window, the caller joined in, the default last day, the total capped at 10,000; the series bucket chosen by span (5 min / 1 h / 1 d), success and failure split, quiet buckets as zeros, the previous span, 5-minute points from the raw rows; the source filter; routes ranked with failures and latency; the p95 estimate and its buckets; a full queue dropping and counting; a flush adding to the hourly summary rather than replacing it |
| `MonitoringEndpointTests` | The request log over HTTP: a call recorded with its route template, status, user, resolved IP and source; failures against their template; a native app's platform and version; secret query values redacted; **no body, password or bearer token stored anywhere**; health, preflights and pages not recorded; each flush adding to the hourly summary; a hung-up caller recorded as 499 and an escaped exception as 500 (and rethrown). The three admin routes: 401 anonymous, 403 for a customer and for support/finance staff naming "admin", the wire shapes, and every bad filter a 400 naming its field |
| `RequestContextTests` | Source detection (§3-MON): the platform header against its list, the old mobile header, a browser by its own headers, a bare client as unknown; the app-version shape; the request context inside a request (IPv4-mapped address, truncated user agent) and outside one |
| `ClientIpTests` | The caller's address (§3-MON): trusted proxies parsed (addresses, networks, loopback kept) and a bad one refusing to start; **a made-up first `X-Forwarded-For` hop no longer starts the sign-in limit afresh**. Plus in `AdminEndpointTests`: the audit row ignores an address no trusted proxy vouches for |
| `PublishedHoursTests` | The server's reading of a published calendar (§3-G): a visit inside one set (or sets carrying straight on over midnight), a stay's drop-off and pick-up in open hours, 23:59 as midnight, closed and unpublished days, malformed hours, the requester's zone deciding both the day and the hour |
| `GuestBookingServiceTests` | Booking as a guest (§3-G): user, pet and booking written together or not at all, the rate-card price, the 24-hour lead time, the calendar, an account email refused (any case or spacing), a suspended one the same, a reused guest keeps its stored details, an unclaimed guest's pet never reused, guest → pending and never back, two first bookings at one email make one guest, the guest's notice and its outbox row, a mail outage not losing the booking, vet visits at the list fee |
| `GuestAccountTests` | A guest becoming an account (§3-G): the link activates, verifies and brings the bookings and pets; single-use; dead after 7 days; reset and verify tokens refused; a set-password token cannot touch an active account; a new link replaces the old; guests cannot sign in; forgot-password sends a guest the set-password link; Google does not link to a guest; the outbox emails guests with the setup link; staff cannot "reactivate" a guest |
| `GuestEndpointTests` | The same over HTTP: the 201 shapes (no user or pet id), dev-mode link, a session never booking as itself, 400 per field with its path, 404, 409 `account_exists` / `not_available` / lead time, 429 per client and per email, the provider's `guestContact` until the account is claimed, set-password signing in with the booking visible, sign-up's `finish_setup`, forgot-password |
| `AvailabilityEndpointTests` | Publishing availability (§3-AV): a vet's save replaces the calendar and owners read the new days, saving the rest of the profile leaves it alone, an empty list closes everything, caretakers the same way, nobody publishes someone else's; refused: non-clock times, backwards hours, overlaps, 13 sets in a day, 401 days, a date twice |
| `DashboardServiceTests` | The dashboards (§3-D): what each card counts (declined/cancelled are not work, "upcoming" is live and not yet over, earnings are completed work at the recorded price, spending is the ledger net of refunds), the viewer's "today" and its clamp, the window reads (overlap, soonest first, status filter, keyset paging across shared start times), and rescheduling — vet only, requested/confirmed only, legality before authority, future only, the owner told in-app and by email, the conditional write |
| `DashboardEndpointTests` | The same over HTTP: every new route 401 anonymous, somebody else's figures and calendar 404, the wire shapes, the window's query string validated into the envelope (each list's own status vocabulary), the unchanged newest-first list, reschedule 200/403/404/409/400 and the owner's notification |
| `AdoptionTransferTests` | **Port of `tests/adoption-transfer.test.ts`, every case** — the specification for R6: preconditions, live engagements and the forced handover, the one-statement transfer (owner and `ownedSince` together), the record staying with the animal, severed grants both ways, rivals closed, one of two concurrent completions winning, reversal, the post-approval refund. Plus: reversal is audited, never refunds, needs support staff |
| `AdoptionServiceTests` | The rules in the reference's `listings.ts`, `applications.ts`, `payment.ts` and `shelters.ts`, which it had no suite for: the directory (available only, definite-yes filters, radius in the total, cursor), drafts, listing an animal and its machine, applying and its refusals, who decides what, one approval per animal, the fee through the ledger, the response rate |
| `AdoptionEndpointTests` | Adoption over HTTP: what is public, every private route 401, the nested wire shapes, 400/403/404/409 per refusal, the `live_engagements` payload, reversal needs support staff, and one adoption walked end to end — apply, review, approve, pay, complete, reverse |
| `AccessServiceTests` | Port of `tests/access.test.ts` — the nine predicates, and what a transfer of ownership ends |
| `PetServiceTests` | Port of `tests/pets.test.ts` — CRUD, the closed transfer backdoor, delete, recommendations, life stage and allergen matching |
| `MedicalRecordServiceTests` | Port of `tests/medical-records.test.ts` — the timeline, who may author what, and the one active-prescription rule |
| `PetEndpointTests` | Every pet route over HTTP: `[Authorize]` on each action, the envelope, the wire shape, the fee omission |
| `BookingServiceTests` | Port of `tests/bookings.test.ts` plus the response-rate half of `reputation.test.ts` — the two tables, pagination, integer pricing |
| `CaretakerServiceTests` | Port of `tests/caretakers.test.ts`, rewritten around SQL search: filters, distance, cursor paging |
| `MessageReviewServiceTests` | Ports of `tests/messages.test.ts` and `tests/reviews.test.ts`, plus the ratings half of `reputation.test.ts` |
| `AppointmentServiceTests` | Port of `tests/appointments.test.ts` plus the vet half of `reputation.test.ts` — the §11.2 tables, the visit summary, V8 on both write paths, the one-directional review, consultation pricing |
| `VetServiceTests` | Port of `tests/vets.test.ts`, rewritten around SQL search: filters, distance to the clinic, cursor paging, and what a vet may not set about themselves |
| `CatalogServiceTests` | The catalogue half of `tests/products.test.ts`, rewritten around keyset paging: every sort walked one row at a time, filters, wildcard escaping |
| `OrderServiceTests` | The M6 half of `tests/orders.test.ts` (lines 1–433) and all of `tests/fulfillment.test.ts`, including the M8 notification case — quoting, S9, oversell, abandoned holds, the status machine, the cancel window, the job. Plus the S9 cases the reference has no counterpart for |
| `NotificationServiceTests` | Port of `tests/notifications.test.ts` — the gate, what each machine announces, href deep links — plus the outbox (claim, lease, backoff, give-up, racing drains), N5 escaping and N7 marking. One reference case inverted: "clears everything when given no id" was the N7 defect |
| `NotificationEndpointTests` | The bell over HTTP: guarded, scoped to the caller, `{ ids }` required (400 on `{}`), and the M8 acceptance walk — a caretaker accepts and the owner's bell says so |
| `PaymentLedgerTests` | Port of `tests/orders.test.ts` lines 434–868 — the provider seam with an asynchronous fake, idempotent and out-of-order intent states, the amount check, refund accounting, the payment state machine. Plus: the refund row exists before the provider is called, an unconfirmed refund stays pending and is retried under the same key, two refunds at once make one, a payment that settles after its order was cancelled is refunded |
| `StripeSignatureTests` | Port of `tests/stripe-signature.test.ts` against Stripe.net's verifier, signatures built by hand: tampering, wrong secret, replay, malformed header, re-serialised body, empty secret |
| `WebhookTests` | Port of `tests/webhooks.test.ts` — the claim protocol (new, duplicate, in-flight, dead worker, failed, exhausted, simultaneous), every handled event type, dashboard refunds, disputes won and lost, subscription ordering and grace, retention |
| `EntitlementTests` | Port of `tests/entitlements.test.ts` — who is a member, dunning grace, free shipping in the quote and at checkout, the consult discount snapshotted, priority booking on appointments **and** bookings |
| `MembershipServiceTests` | The membership routes the reference had no suite for: demo checkout through the reconciler, cancel/resume, portal, M2 and M14 failing closed, M15 customer reuse with a fake Stripe |
| `PaymentEndpointTests` | §9.4 over HTTP: buy Plus → free shipping and the 20% consult discount; the webhook refuses everything without a secret, rejects bad signatures, and processes one event delivered twice exactly once; the lead-time 409 carries the member window |
| `AdminServiceTests` | Port of `tests/admin.test.ts` — staff roles, search (every sort walked one row at a time, wildcards escaped), detail, every account action, staff-role changes and the last admin (including two admins demoting each other at once), soft delete, the audit log, settings, stats — plus professionals and finance, which the reference had no suite for |
| `AdminEndpointTests` | The console over HTTP: anonymous 401, customer 403 with an explanation (D2), the role matrix, Journey 7 (suspend → next request 401) and Journey 8 (refund → ledger and customer view), malformed actions, the audit row's actor and IP, settings reaching `/config`, V11 from the vet's side |
| `VetEndpointTests` | M5 over HTTP: every private route 401, the public three 200, no contact details in search, 403 vs 409, somebody else's appointment 404, the visit summary stamped with this appointment and the access check's vet whatever the body says, the one-way review, V11 |
| `StoreEndpointTests` | M6 over HTTP: S9 on quote and order, refused identically whatever the pet holds; the Rx 409 with its quote; **a tampered body charged the server's total**; duplicate lines 400; somebody else's order 404; customers cannot move orders; the ops queue; cancel window and refund |
| `BookingEndpointTests` | What is guarded and what is deliberately public, 409-vs-403, and the §6.4 acceptance walk |
| `AuthServiceTests` | Port of `tests/auth.test.ts` — hashing, credentials, registration, OAuth linking |
| `EmailFlowTests` | Port of `tests/email-flows.test.ts` — tokens, verification, reset, watermark |
| `AuthEndpointTests` | REQUIREMENTS §3.4 acceptance over HTTP, rate limits, revocation |
| `UserEndpointTests` | The two projections, self-only patching, the privilege boundary |
| `MobileTokenTests` | Dual auth, rotation, replay detection |

---

## 3-DEP. Deploying to a Linux host (2026-12-22, branch `deployment`)

The client has a netcup VPS (`v2202612486280584006.luckysrv.de`,
`62.83.193.64`). Today's review server is IIS on Windows
(`http://13.238.107.47:8080`). The new layout (`deploy/README.md`, "The
Linux host: runbook"):

- **One origin.** nginx terminates TLS (Let's Encrypt), serves `web/dist`
  and passes `/api`, `/health` and `/swagger` to the API on
  `127.0.0.1:5000`. No CORS, no `CrossSiteCookie`, Safari works, and the
  CSP's `connect-src` is `'self'` plus Stripe only.
- **The API**: a self-contained linux-x64 build under systemd
  (`deploy/linux/leash-api.service`). Every setting and secret is in
  `/etc/leash/api.env`, not in the release folder (§6 of the hosting
  checklist). The data-protection keys are in `/var/lib/leash`, so a deploy
  doesn't sign everyone out.
- **PostgreSQL 18** on localhost: the `leash` role (not a superuser), the
  `leash` database and a separate `leash_register` for the deleted-accounts
  register.
- **Scripts**: `deploy/publish-linux.sh` (on the PC: bundle, optionally
  upload and install), and in `deploy/linux/`, `setup-server.sh` (once),
  `migrate.sh status|apply|init [--demo]`, `install-release.sh [--migrate]`
  (health check and rollback) and `backup-db.sh` (nightly, 35 days).
- **Logs**: journald 30 days, nginx access log without query strings (30
  days), PostgreSQL logs connections and never statements.

Code changes:

- `NetworkSetup` honours `X-Forwarded-Proto` as well as `X-Forwarded-For`,
  from trusted proxies only (loopback, plus `Network:TrustedProxies`).
  Without it, the session cookie (`SameAsRequest`) was not `Secure` behind
  nginx, and Google sign-in would build an http redirect URI.
  `ClientIpTests` covers both cases.
- The IIS `web.config` CSP now allows `http://13.238.107.47:8080`
  (the review server's API over plain http). Before this, a redeploy of the
  repo's `web.config` blocked every API call there.
- `WebSecurityPolicyTests` checks the nginx site's policy as well as the IIS one.

**Deployed 2026-12-22** to https://v2202612486280584006.luckysrv.de (Debian 13,
nginx 1.26, PostgreSQL 18), with demo data (`migrate.sh init --demo`), no email and
demo payments. Checked from outside: `/health`, http→https, deep links, the CSP,
the session cookie (`secure; samesite=lax; httponly`), a session that
survives an API restart, and ports 5432 and 5000 closed. Two fixes came out of
the first run (`8b7e065`): the OS check overwrote the server name, and nginx
couldn't read `config.js` inside the private `/etc/leash`. **Not walked in a
browser yet.** Still
open: off-server encrypted backups, the client's own domain, Resend, Stripe
and §6 of the hosting checklist (see §4).

---

## 3-VAL3. Validation owned by the API — phase 3 (2026-12-09, branch `api-validation`)

Phase 3, "the web switched over" (V6 in `VALIDATION_PLAN.md`; §9 has the
detail). The web keeps no copy of a server rule.

**What landed (web):**

- **Server messages on the field**, from `lib/serverErrors.ts`
  (`applyServerIssues`, `serverProblems`, `errorMessage`, `refusalCode`):
  - the pet, signup and guest forms;
  - booking and appointment requests;
  - the caretaker, vet and shelter profiles;
  - the visit summary, the adoption application, change email, checkout;
  - set and reset password, and reviews.

  About 40 `e instanceof Error ? e.message : …` fallbacks now go through
  `errorMessage`, which also lists a 400's issues.
- **Steps check before moving on** (`X-Leash-Validate-Only`):
  - booking and appointment requests, signed-in and guest. Lead time,
    including the earliest allowed time and a Plus link for non-members, and
    open hours show under the date or time (`lib/requestProblems.ts`).
  - checkout's address;
  - a caretaker's or vet's hours, debounced, in `AvailabilityEditor`.
- **Buttons read `actions`** (`lib/actions.ts`): the booking and
  appointment pages, the caretaker, vet and shelter dashboards, orders,
  adoption applications, and removing a pet. The late-cancel prompt appears
  only when the server sends the warning.
  - Behaviour change on the shelter dashboard: Approve no longer shows on a
    *submitted* application (the server never allowed it), and Decline now
    shows on an approved one (the server allows it).
- **Deleted:**
  - `lib/cancellation.ts` and `lib/booking-priority.ts`;
  - `canCustomerCancel`;
  - `stayProblem`, `hoursProblem` and `MAX_SLOTS_PER_DAY`;
  - the guest species rule;
  - the reschedule future-time check;
  - the password length checks;
  - the email and phone patterns in `guestProblems`.

  zod schemas check only that required fields are filled. Shown limits come
  from `/config` (`usePublicRules`). `lib/pricing.ts` stays as an estimate.

**What landed (API):**

- `EmailRule.ValidEmail()` on every email field. FluentValidation's
  `EmailAddress()` passed `sam@nowhere`, which the web used to catch.
- A blank allergy and a too-long one each say what is wrong. They shared
  "cannot be blank".

**Tests:** +7 in `ValidationContractTests` (1643 in all):

- the allergy messages, for both pet validators;
- the email rule on signup, forgot password, guest contact and change email.

**Walked** in headless Edge at 1280 and 390 px, with a scratch API and
database, using bad input:

- the pet form (decimal, out of range, future birthday);
- overlapping vet hours;
- a too-soon appointment (24 h, the earliest time, the Plus link);
- a guest's bad email and phone;
- signup (a short password, a taken email);
- checkout (a ZIP that is too long);
- the shelter dashboard's buttons;
- an order's Cancel, shown and hidden;
- a booking's late-cancel prompt.

Every message showed on its field, or under the time.

**Open:**

- The visit summary still shows according to the appointment's status.
- The API's postal code only needs to be filled, while the reference asks
  for 3 or more characters. That gap predates this work.
- Q1, Q2 and Q4 in VALIDATION_PLAN §6.

## 3-VAL2. Validation owned by the API — phase 2 (2026-12-09, branch `api-validation`)

Phase 2, "no copied rules" (V3, V4 in `VALIDATION_PLAN.md`; §8 has the
detail). The API now says which buttons to show, and checks a form without
saving it. Phase 3 (the web switched over) is §3-VAL3.

**What landed:**

- **`actions` on lifecycle records (V3).** Each action is
  `{ allowed, reason?: { code }, warning?: { code, hours } }`.
  - Bookings: accept, decline, start, complete, cancel, review.
  - Appointments: confirm, decline, start, complete, cancel, reschedule,
    review.
  - Orders: cancel, pay.
  - Adoption applications: review, approve, reject, withdraw, pay, complete.
  - Pets: delete.
  - They appear on the caller's own reads, lists and write answers. Store
    operations and a caretaker reading a pet get none.
  - Each service's move check (`CheckMove`) is one method the write and
    `ActionsFor` both call.
  - `reason.code` is the write's 409 code, or `not_permitted` for the other
    side's move.
  - Rules about other records (a rival approval, live bookings) stay the
    write's.
- **The late-cancellation warning is on the server.** `actions.cancel.warning`
  is `{ code: "late_cancellation", hours: 12 }` inside 12 hours of the start,
  or after it. Cancelling stays allowed and free (C14).
- **Check without saving (V4): `X-Leash-Validate-Only: true`.**
  - Any write: `204` or the same `400`. The validation filter answers before
    the action runs.
  - `POST /bookings` and `POST /appointments` also run every database rule,
    in a transaction that is never committed.
  - The two guest endpoints run the booking's rules but never the account
    (that would reveal whether an email is registered) or the agreement.
- `/config` `rules.actionCodes`; web types `ActionState`, `*Actions` and
  `PublicRules.actionCodes` (`web/src/types`). No screen reads them yet.

**Tests:** `ActionsContractTests` (+40; 1636 in all). The tables check, for every status
and both sides, that `allowed` matches whether the write succeeds and that
the refusal codes match, for bookings, appointments (and reschedule), orders
and applications. Also covered:

- reviews both ways and once;
- the late warning (11 h yes, 13 h no, after the start, never when
  finished);
- the adoption fee and completion;
- pet delete;
- store operations without buttons;
- the JSON shape;
- `actionCodes`;
- validate-only on a pet, a booking, an appointment and a guest booking, each
  saving nothing.

No existing test changed.

**Not walked in a browser or a scratch API:** no screen changed, and the
endpoint tests run over HTTP.

## 3-VAL. Validation owned by the API — phase 1 (2026-12-08, branch `api-validation`)

**Asked for:** the client wants the API, not the React app, to own validation,
so the mobile app gets it without rebuilding it. The analysis and the
three-phase plan are in `VALIDATION_PLAN.md`. Phase 1, "unblock mobile"
(V1, V2, V5), is built; phase 2 is §3-VAL2.


**What landed:**

- **Codes on every refusal (V1).** Each issue of a 400 is
  `{ path, message, code, params? }` (`code` from `IssueCodes`:
  `required`, `too_long`, `out_of_range`, `invalid_choice`, `invalid_type`, …;
  `params` such as `{ min: 1, max: 400 }`). Every 409 carries a `code` from
  the closed `ConflictCode` set (40 codes). `ApiResults.Conflict` takes one as
  its first argument, and the eight codes the web already read are unchanged.
  `Leash.Core/Validation/ErrorCodes.cs`, `Leash.Api/Http/ValidationIssues.cs`.
- **A wrong JSON type names its field.** `weightLbs: 12.5` answers
  `invalid_type` "Enter a whole number" on `weightLbs`, where it used to be a
  bare "Invalid JSON body" that the pet form turned into "Couldn't save".
- **Plain-English default messages.** Rules without their own message no
  longer say "The length of 'Name' must be…". They are pinned to English
  (`Validation/DefaultMessages.cs`).
- **The pet rules follow the web form (V2, owner's decision 2026-12-08).**
  Breed and photo are required and weight is 1–400 whole pounds, on create and
  on any edit that sends the field. The add-pet form asks for whole pounds
  (`step="1"`, zod `.int()`, `noValidate`). Two existing bugs in the edit
  validator were fixed: a too-long name's message, and the `weightLbs.value` /
  `dob.value` paths.
- **The rules are published (V5).** `GET /config` → `rules` has the lead time
  (24 h / 2 h for members), `lateCancellationHours` (12, now
  `Services/LateCancellation.cs`), `maxSlotsPerDay`, `maxAvailabilityDays` and
  both code lists. The OpenAPI document carries every validator's required
  fields, lengths, ranges and patterns (`MicroElements.Swashbuckle.FluentValidation`
  7.3.3, compatible with Swashbuckle 10.2.3).
- **Web types:** `ApiIssue` (`api/_client.ts`) and `PublicRules` (`types`).
  No screen reads the codes yet; that's phase 3.

**Tests:** `ValidationContractTests` (+28; 1596 in all): a code and params for each
kind of rule; the wrong-type and not-JSON bodies; the V2 pet rules on create
and edit; the 409 codes on signup and pet delete; the code lists unique and
snake_case, keeping the eight the web reads; no `code =` hidden in a
conflict's extras; `/config`'s rules; the OpenAPI constraints. Two existing
tests changed: a plain taken-email 409 now has `email_taken`, and the
third-party-photo test's pet has a breed. In the full run `RestoreDrillTests` once timed out in its cleanup
(`DROP DATABASE … WITH (FORCE)`, left a `petapp_test_drill_*` database behind);
it passes alone and the drop takes 0.3 s by hand, so it is load, not this change.

**Checked in a running API** (a scratch build on :5002 against a copy of
`petapp_dev`, since stopped and dropped). As an owner: `12.5` lb, several
mistakes at once, a valid pet (201), deleting a pet with history
(`has_history`), a booking at 3 hours' notice (`lead_time` with `earliestAt`).
As anonymous: signup with a taken email (`email_taken`). As support staff: an
unknown user-status filter (`invalid_choice`). As a shelter: a body that isn't
JSON. Not walked in a browser: the only screen change is the pet form's
weight field.

**Left for later:** see VALIDATION_PLAN.md §7 (codes on the ~20 non-validation
400s, staff-only `Must` rules that answer `invalid`, the custom messages'
punctuation, query-string type errors).

## 3-NAV. The signed-in sidebar (2026-12-06)

**Asked for:** the menus had grown in four places — the header, the
dashboard's role toggle and its footer links ("Your data · Delete your
account"), and 15 admin tabs in one wrapping row — and some pages (orders,
Leash Plus, the profile pages) had no menu entry at all. The owner chose
**option A**: one sidebar for every signed-in user now, the dashboards left as
they are; splitting a dashboard into separate pages (option B) only if the
client asks, since it reverses the one-page-per-role decision (§3-D).

**What landed** (`web/` only; no API or database change):

- `lib/nav.ts` — the whole menu in one place: `navGroups(user, view)`,
  `dashboardView` (moved out of DashboardPage), `hasSidebar(pathname)`.
  Groups: the role's own (Dashboard; Your listing / Clinic profile / Shelter
  profile), Shopping (Orders; Leash Plus for owners), then for staff, by role
  as the API enforces it: System (monitoring, settings), Administration
  (Overview), People, Money, Operations, Privacy & compliance; Account (Your
  data, Delete account) always last. System before Administration and Account
  at the end: the owner's order, 2026-12-06.
- `components/app/AppSidebar.tsx` — `SignedInFrame`: the sidebar beside the
  page from `lg` up, a "Menu · <current page>" bar and a drawer below it; the
  role switch ("Viewing as") at the top for multi-role people, which opens that
  role's dashboard. App.tsx puts the frame outside PageTransition, so it stays
  put while the page changes.
- Removed: AdminShell's tab row (its role list moved to `lib/nav.ts`), the
  header's role toggle (desktop and phone sheet), the dashboard footer links.
  The dashboard keeps its "Viewing as" toggle below `lg` only.
- The header highlights the most specific item: Admin, not Dashboard as well,
  on `/dashboard/admin/*`.
- **Full width, docked, collapsible** (owner, same day): the sidebar sits on
  the window's left edge and collapses to a 72 px icon rail (tooltips; the
  choice kept in this browser); the page fills the rest of the window
  (`.app-page` in `index.css` lifts each page's centred max width) and the
  header spans the window on these pages. Public pages stay centred.
- Pages with the sidebar: `/dashboard/*`, `/account/data|delete|membership`,
  `/store/orders/*`, `/booking/:id`, `/appointments/:id`, `/adoptions/:id`.
  Not the public pages, sign-in, onboarding, `/booking/new` or `/vets/book`.

**Checked:** `npm run build`, `oxlint --deny-warnings`; a walk in headless Edge
against a production build and a scratch copy of the demo database — owner,
owner+caretaker, vet, vet+owner, shelter, ops, support+finance, privacy and
admin, at 1280 and 390 px: the exact menu each sees, the current item on every
page they own and every admin page they can open, the role switch, the drawer
(Escape closes it), the header's current item, no sidebar on a public page or
signed out, no 5xx, no script error, no sideways scroll — 642 checks, 0 failed;
with the docked layout, 687: the sidebar at the left edge, the page from the
sidebar's edge to the window's at 1280 and 1920, collapse kept across pages
and a reload.
`dotnet test` was not rerun: nothing outside `web/src` changed.

## 3-GDPR. GDPR (client, plan 2026-11-28) — Phases 0–6 done

The brief is **`GDPR_PLAN.md`**: where things stand (Part A, gaps G1–G22),
the decisions the client, lawyer and accountant must make (Part B), the
personal data map (Part C), eight phases (Part D), and the acceptance
checklist (Part F). All GDPR work is on **one branch, `gdpr`** (one commit per phase).

| | Phase | |
|---|---|---|
| **0** | Inventory and guardrails — the map, coverage tests, records-of-processing draft, DPIA screening | ✅ **2026-12-03** |
| **1** | Third-party leaks and safe defaults — own fonts and photos, the image rule, Stripe.js on the card step, mailer, emailed tokens out of URLs, CSP | ✅ **2026-12-03** |
| **2** | Notices, acceptances and consents — versioned documents, acceptance and acknowledgement records, the age box, the update prompt and terms gate, consents, Admin → Legal, the legal drafts | ✅ **2026-12-05** (every document a draft pending legal review; the 12 questions in `docs/legal/lawyer-review-checklist.md`) |
| **3** | Erasure, resumable and verified — self-service and admin deletion, the 7-day window, blockers, a leased batched job, verification, G3 | ✅ **2026-12-03** (D3, B1, U6, U7 on the recommended answers, still open) |
| **4** | Privacy rights workflow — "Your data" (copy, portable file, requests), email change, the privacy register with deadlines, restriction and objection | ✅ **2026-12-04** (Art. 15(4) limits and identity checks on the recommended answers, still open) |
| **5** | Retention, minimization, the deleted-accounts register and the restore gate | ✅ **2026-12-05** (D7 approved; D8–D10, D14, D17 on the recommended answers; the staging restore drill waits on U1) |
| 6 | Security, transfers, breach readiness | needs U1–U5, U8, U9 |
| 7 | Walk, load test, sign-off | last |

### Phase 0 — what landed

- **`API/src/Leash.Core/Privacy/`** — `PersonalDataMap`: one rule for each
  of the **474 columns in 37 tables** (in schema order) and **19 locations
  outside PostgreSQL** (backups, Resend, emailed links, app and
  infrastructure logs, Stripe, Stripe.js, Google sign-in, Google Fonts,
  Unsplash, user-typed image hosts, the session cookie, the cart in
  `localStorage`, exports, staff exports, and "none" entries for temp files,
  uploads and cache). Each rule: class (personal / Art. 9 / Art. 10 /
  credential / confidential business / not personal), shape, record kind,
  purposes (B2), subjects, export (none / access / access + portability),
  erasure, retention, owner, processor, the decisions it waits on (every one
  open, so every personal rule is **provisional**), and what free text may
  contain. Plain data — nothing in the running app reads it yet; Phases 3–5
  will.
- **`PersonalDataCoverageTests`** (24) and **`PersonalDataDocumentTests`**
  (3): an unmapped column, a stale rule, a shape that does not fit the type,
  unflagged free text, an exportable credential, an unknown purpose, or an
  integration in the source with no external location — `Email:*`,
  `Payments:*`, `Auth:Google:*`, `AddHttpClient`, an absolute host in the API
  or web app, a cookie, a browser storage key, **any new web dependency** —
  fails the build. Each check has a proof test that breaks a copy of the map.
  `docs/personal-data.md` must equal the map's rendering.
- **`docs/personal-data.md`** (generated; regenerate with
  `UPDATE_PRIVACY_DOCS=1 dotnet test --filter PersonalData` in `API/`) and
  **`docs/dpia-screening.md`** (hand-written), both provisional, for the
  client's lawyer.
- **Found, recorded, not fixed** (Phase 0 changes no behaviour):
  **G21** — reset, verification and set-password tokens travel in URL query
  strings, so IIS access logs and browser history record working sign-ins;
  **G22** — the background-check action keeps a free-text staff note forever
  in the audit log. Both in `GDPR_PLAN.md` A2, proposed for Phases 1 and 6.
- **U4, U8, U9** checked in the code (`GDPR_PLAN.md` A4): no check vendor,
  only a hand-set status and a note; IIS W3C logs on by default and never
  deleted; no export feature in the app. The owner's answers are open.

### Phase 1 — what landed

No page sends visitor data to a third party any more, except Stripe on the
card step. Details and departures: `GDPR_PLAN.md` Phase 1.

- **Fonts** bundled from Fontsource (`web/src/fonts.ts`); the Google Fonts
  links are gone (G5).
- **Photos** served from `web/public/photos` (45 files named by Unsplash id,
  plus picker thumbs); `photos.ts`, `Avatars` and the seed point there (G5).
- **The image rule** (G6, client option 1): `photoUrl` and `avatarUrl` must
  be `/photos/<name>.jpg` or empty (`OwnImages`); anything else is a 400 with
  "Choose one of Leash's photos…". Google sign-in no longer asks for or
  stores the profile picture.
- **`db/changes/009_own_images.sql`** (data only) rewrites existing avatars
  and pet photos to our own. **Apply it to `leash_review`** (deploy/README.md).
  Applied to `petapp_dev` on this PC.
- **Stripe.js** from `@stripe/stripe-js/pure`: loaded only when the card step
  shows.
- **Mailer** (G11): logs recipient and subject only; outside Development no
  Resend key means the API **refuses to start** unless `Email:Provider=none`.
  **The review server's `appsettings.Production.json` needs
  `"Email": { "Provider": "none" }` before the next deploy.**
- **Emailed tokens** in the URL fragment, `#token=…` (G21); the pages read it
  with `useLinkToken` and wipe it; old `?token=` links still work.
- **Content-Security-Policy** header in `web/public/web.config`.
- **The map** drops Google Fonts, Unsplash and user image hosts (16 external
  locations now); `docs/personal-data.md` regenerated.
- **Walk**: 20 public pages in headless Chrome with a net log; they contact
  only the frontend, the API and Vite's reload socket.

**The rule from now on** (ARCHITECTURE §2, step 1b): a new column,
integration, cookie, browser store or web package adds its map rule in the
same commit. And no page loads a script, style, font or image from another
host: the CSP refuses it, and `ThirdPartyLeakTests` names the hosts.

### Phase 3 — what landed

A person can delete their account, and an admin's deletion now erases
everything the map says it should. Details and departures: `GDPR_PLAN.md`
Phase 3.

- **"Delete your account"** (`/account/delete`, linked from the dashboard):
  what goes and what stays, the blockers with links (D2), now or in 7 days
  (D1), the password (or a sign-in in the last 10 minutes for an account
  without one). The account is **restricted at once**: signed out
  everywhere and hidden from search, profiles, listings and new bookings.
  The 7-day choice emails a cancel link (`/cancel-deletion#token=…`).
- **The erasure job** (`ErasureService`, `ErasureRunner`, `ErasurePlan`):
  27 ordered steps.
  - **Database steps**: batches of 1,000 rows, each its own transaction.
    The job is leased, and every batch renews the lease.
  - **Idempotent**: a step only matches rows that still hold the data.
  - **Then**: the Stripe customer, a **verification** step, and the
    confirmation email.
  - **No false "complete"**: an outage leaves it `pending_external`; a
    failed verification leaves it `failed` and puts an entry in the Errors
    tab.
  - **`ErasureWorker`** works due and interrupted jobs every minute.
- **What it does**: messages "Message deleted", reviews keep their stars
  without words, reviews about the person deleted, pets and health records
  deleted (a pet a vet visit needs is kept as "A pet"), notes and adoption
  answers blanked, provider profiles emptied, the IP addresses and the typed
  words in the logs removed. Orders and payments stay (D3).
- **Admin delete** uses the same pipeline with no window. Blockers need a
  reason, which is audited. The console shows the job, and an admin can
  cancel a scheduled one.
- **G3**: audit summaries name the account by id; **`010_erasure.sql`**
  rewrote the existing ones and adds `erasure_jobs` and `erasure_steps`.
  **Apply it to `leash_review`** (deploy/README.md). Applied to `petapp_dev`.
- **Decisions**: D1, D2 and D4–D6 closed. **D3, B1 (vets, shelters), U6 and
  U7 are built on the recommended answers** and stay open for the accountant
  and the lawyer (`GDPR_PLAN.md` B3).
- **Walk**: blocked, 7-day window, cancel by the link, delete now, the
  caretaker's view, admin override with a reason. All in headless Edge on
  `petapp_dev`.

### Phase 4 — what landed

Every data-subject right has a path, tracked against its deadline. Details
and departures: `GDPR_PLAN.md` Phase 4.

- **"Your data"** (`/account/data`, linked from the dashboard): download a
  copy (HTML page or JSON) or the portable file (JSON) after the password
  (or a recent sign-in). Ready at once, for 7 days; asking again closes the
  previous link. Ask to correct, restrict or object; withdraw an open
  request. **Change the email**: the new address gets a link
  (`/confirm-email#token=…`), the current one stays until it is used, and
  the old address is told (G12).
- **The files are never stored** (`ExportPlan`, `ExportDocument`): built
  from one database snapshot at download. The columns come from the map;
  rows someone else wrote return only the person's part (Art. 15(4)), and
  activity lines say "Another person". `ExportPlanCoverageTests` fails if
  the map exports a column no section returns.
- **The privacy register** (Admin → Privacy; staff role **`privacy`**, which
  admin holds): open requests first, the most overdue at the top. Record a
  request that came by email, phone, post or in person; verify identity;
  extend once with a reason (emailed); complete or refuse. Completing an
  erasure runs the Phase 3 job; a restriction sets `restrictedAt`; an
  objection is upheld for P11–P14. Every view, action and download is
  audited.
- **Restriction and objection to P14** leave the person out of the admin
  leaderboards.
- **`011_privacy_requests.sql`**: `privacy_requests`, and `pendingEmail`,
  `restrictedAt`, `objectedTo` on `users`. **Apply it to `leash_review`**
  (deploy/README.md). Applied to `petapp_dev`.
- **Walk**: copy downloaded (page and JSON), a correction asked and
  answered, the email changed by the link, a restriction recorded,
  applied and lifted, the person seeing both answers. All in headless
  Edge on `petapp_dev`.

### Phase 2 — what landed

Built without waiting for the lawyer; every document stays **DRAFT —
PENDING LEGAL REVIEW** until one approves it. Full account:
`docs/legal/PHASE_2_COMPLETION_REPORT.md`; the plan's block in
`GDPR_PLAN.md` Phase 2.

- **`013_legal.sql`**: `legal_documents` (versioned, Markdown text, draft
  or published, `legalReview` pending/approved with a reference, material
  or a correction, effective date; **a published row is frozen by a
  trigger**), `terms_acceptances`, `notice_acknowledgements`, `consents`
  (no IP address anywhere). **Apply it to `leash_review`**
  (deploy/README.md), then publish the first versions from Admin → Legal.
  Applied to `petapp_dev`, with `D002_legal_documents.sql` (version 1 of
  each, accepted by every seeded account).
- **Signup, Google sign-up, guest booking** carry the terms and notice
  versions shown and an age box; recorded in the same transaction.
- **New terms** (material) are asked once by a prompt; until accepted,
  creating a booking, appointment, order, membership or adoption
  application answers 409 `terms_required`. A new notice is acknowledged.
  Corrections are not asked again.
- **Consents**: marketing email and optional cookies exist and are **not
  offered** (D13; `Legal:Consents:*`). Your data shows them and the
  acceptance history.
- **Admin → Legal**: privacy staff read; only admins draft and publish,
  with an explicit review status; audited.
- **Legal drafts** in `docs/legal/`: privacy notice, terms, cookie policy,
  caretaker, vet and shelter agreements, the lawyer review checklist.
- **Config**: `Legal:MinimumAge` (18), `Legal:MinimumAgeByCountry:{CC}`,
  `Legal:Language` (en), `Legal:Consents:MarketingEmail` and
  `:OptionalCookies` (false).

### Phase 7 — what landed

The whole system walked and loaded; the sign-off written up honestly.
Details: `GDPR_PLAN.md` Phase 7 and **`docs/gdpr-signoff.md`** (each Part F
line, the evidence, what is open and whose, the load numbers, the lawyer's
pack).

- **`GdprAuthorizationWalkTests`** (+11 tests): every GDPR endpoint × nine
  callers, and a guard for new routes.
- **The browser walk**: nine callers × 1280 and 390 px on a production
  build against a scratch database: 144 screen visits, 854 checks (heading,
  no error screen, no 5xx, no script error, no other host, no sideways
  scroll), none failed.
- **The load run**: a 1.8 GB scratch database (305k bookings, 930k messages,
  700k activity rows, 2.2M requests) with an owner of ~375,000 rows, a
  caretaker with 35,000 bookings and a vet with 1,000 visits. Every copy
  complete, every erasure verified. Fixed: the erasure batch on
  partitioned logs read the whole activity log per batch (365 → 56 ms a
  batch at 700k rows); "this person's profile" as `IN (…)` inside an `OR`
  read whole tables (blockers check 44–46 → 3–6 ms); **`015`** indexes the
  messages and reviews a person wrote (an ordinary erasure read 2M message
  rows; now none). **Recorded, not changed**: "delete now" for the largest
  account takes 15–30 s inside the request (disk-bound); its JSON copy is
  141 MB, built in memory.
- **Not done**: the restore drill on staging (U1) and the breach tabletop
  drill — both need people and a host. Handing the pack to the lawyer is
  the client's step.

### Phase 6 — what landed

Staff looks at people's data are on record, and the paperwork for
processors and breaches exists. Details and departures: `GDPR_PLAN.md`
Phase 6.

- **`014_staff_access.sql`**: `staff_access_log` — who, which screen,
  every account shown, the record opened, the filters (never typed text),
  when. A trigger refuses any update and any delete before 6 years; the
  retention job deletes after. **Apply it to `leash_review` before the API
  from this build starts** (admin screens fail without it). Applied to
  `petapp_dev`.
- **Seventeen staff screens record each look** (`StaffAccessKinds`): a
  person's page, deletion status, terms and consents; user search,
  professionals, payments, memberships; the privacy register, a request,
  its download; who owes the terms; activity, requests, error events,
  business leaderboards; an order opened by store operations and the
  fulfilment queue. A refused read records nothing.
- **Admin**: `GET /admin/access-log` (admin); on each user page **"Who
  opened this person's data"**, and for staff **"What this staff member
  opened"**.
- **Documents**: `docs/processors.md` (B5), `docs/breach-runbook.md`
  (Art. 33/34, templates, the drill), `docs/staff-data-policy.md` (U9),
  `deploy/README.md` §6 EU hosting checklist and §7 server logs (U8),
  ARCHITECTURE's privacy-by-design checklist, lawyer questions 13–16, the
  privacy notice and DPIA screening updated.
- **Adoption form**: the children field is a count, and applicants are
  asked not to name the people they live with.
- **Waiting on people**: the tabletop drill with the client; U1, U2, U3,
  U5, U8, U9 and the runbook's contacts from the owner; the lawyer's
  review of every row and questions 13–16.

### Phase 5 — what landed

Nothing is kept longer than its rule says, and a restored backup cannot
bring an erased person back. Details and departures: `GDPR_PLAN.md`
Phase 5.

- **The retention job** (`PrivacyRetention`, every 6 hours): 16 rules, each
  tied to its decision — the activity log (security 12 months, the rest 24
  with whole month partitions dropped, IPs 90 days; **D7, approved
  2026-12-05, replaces "forever"**), the audit log and finished erasures 6
  years, answered privacy requests 3, tokens at expiry, notifications 12
  months, adoption answers 6 months after the decision, webhook payloads
  30 days (the fulfilment job's 90-day purge is gone). One lock, batches
  of 5,000, every run recorded with counts only. Periods are settings
  (`Privacy:Retention:*`).
- **Accounts**: unclaimed guests erased 90 days after their last booking
  (D9 — closes the "guests stay forever" item in §4); accounts unused for
  3 years warned by email, then erased 30 days later unless they sign in
  (D8). Both through the Phase 3 job; staff and accounts with something
  under way are left alone.
- **The deleted-accounts register**: a separate database
  (`ConnectionStrings:Register`, `db/register.sql`) listing the ids of
  erased accounts, written first by every erasure. **Outside Development
  the API will not start without one** unless
  `Privacy:Register:Provider=none` is set deliberately.
- **The restore gate**: at every start the API compares the database with
  the register. If an erased account is back, it refuses to start until
  `dotnet Leash.Api.dll --reconcile-restore` replays the erasure. Runbook:
  `deploy/README.md`, "Restoring a backup". Drilled with real `pg_dump`
  and `pg_restore` in the test suite; **the staging drill waits on U1**.
- **D17**: owner coordinates stored to 2 decimals (about 1 km).
- **Admin → Retention** (staff role `privacy`): the last run and what each
  rule changed, the register, and an alert if erased accounts are back.
- **`012_retention.sql`**: `retention_runs`, `users."inactivityWarnedAt"`,
  four cut-off indexes, coordinates rounded. **Apply it to `leash_review`**
  (deploy/README.md). Applied to `petapp_dev`; `petapp_register` created.

---

## 3-MON. Admin monitoring dashboard (client, 2026-11-28) — done

The client asked for a monitoring area in the admin console with four
sections: an **Overview** (API success and failure graphs, plus booking and
money leaderboards), **Activity** (every business action), **Errors** (server
and browser), and **API requests** (every call: status, who, IP, source).
Each list is filterable and paginated, and it must stay fast as the data
grows. The plan below was approved on 2026-11-28, along with these decisions:

| | Owner's decision, 2026-11-28 |
|---|---|
| **Access** | The whole monitoring area is **admin only** (`StaffGate`, `admin` role, in the service). Owners, caretakers, vets, shelters and the other staff roles see none of it |
| **Retention** | API requests **30 days**; errors **90 days**; activity **indefinitely**; hourly API summaries **13 months** |
| **Charts** | **Recharts**, loaded only on the admin monitoring pages (its own lazy chunk) |
| **Browser errors** | **Yes**: crashes and unhandled JS errors are recorded beside server errors, with nothing sensitive (no bodies, no tokens, no passwords, no owner or pet details) |

### The design

| | Activity | Errors | API requests |
|---|---|---|---|
| Volume | medium | low, spiky | **high** |
| May a row be lost | **never** | rarely | under overload |
| Written | **inside the action's own transaction** (like `IAuditLog`) | queued, written off the request path | queued in memory, batched `COPY` off the request path; a full queue drops and counts |
| Table | `activity_events`, **monthly partitions** | `error_groups` (by fingerprint) + `error_events` | `api_requests`, **daily partitions**; `api_stats_hourly` for the charts |

Every log query is time-bounded and keyset-paged, with capped totals and a
statement timeout. Charts read the hourly summaries, never the raw rows.

### The phases

| | | |
|---|---|---|
| **0** | Schema `006`, the trusted-proxy IP fix, the request context and source detection, the partition and retention job | ✅ **2026-11-28** |
| **1** | Request logging (middleware → bounded queue → batched `COPY` + hourly upsert), the Requests tab, the two API charts | ✅ **2026-11-28** |
| **2** | Global exception handler (500 in the envelope), error-log capture from `ILogger` and the jobs, browser errors (`POST /client-errors`, rate-limited), grouping, the Errors tab | ✅ **2026-11-28** |
| **3** | `IActivityLog` in every service's transaction (74 actions), a test that fails if a mutating endpoint records nothing, the Activity tab, the user timeline | ✅ **2026-11-28** |
| **4** | Booking and money leaderboards, headline tiles. *Earned* = completed work at its recorded price; *Spent* = the ledger net of refunds plus completed care settled offline | ✅ **2026-11-28** |
| **5** | Load test on a scratch database (10M requests, 2M actions; list < 150 ms, chart < 300 ms), the walk, the docs. Two chart queries reshaped, schema `008` (five indexes) | ✅ **2026-11-28** |

### Phase 0 — what landed

| | |
|---|---|
| **Schema `006_monitoring`** | `activity_events` (partitioned by month), `api_requests` (partitioned by day), each with a `_default` partition; `error_groups`, `error_events`, `api_stats_hourly`; `leash_ensure_partition()` and `leash_add_counts()`. Ids are bigint identities, with no foreign keys onto users, so a log never blocks scrubbing an account. Applied to `petapp_dev` and `leash_review` |
| **Partitions are made at run time** | `TelemetryMaintenance` (Core) run by `TelemetryMaintenanceWorker` (API, every 6 h, first run 5 s after start): request days from yesterday to 3 ahead, activity months from this one to 2 ahead. A row that arrives before its partition exists lands in the default partition, and `leash_ensure_partition` moves it in when the partition is made, keeping its id. **No change script ever creates a dated partition** (it would build a different schema depending on the day it ran) |
| **Retention** | A request day is `DROP`ped once all of it is past 30 days. Stray default rows, `error_events`, `error_groups` not seen in 90 days and hourly rows over 13 months old are deleted in 5,000-row batches. Activity is never touched. It only drops partitions whose name it made (`api_requests_pYYYYMMDD`), never the default or one attached by hand. `Telemetry:Retention:*` overrides, clamped to at least 1 |
| **Safe everywhere** | An advisory lock: one instance runs, the others skip. Each DDL statement runs with `lock_timeout = 5s`, so it gives up rather than queueing inserts behind a long query |
| **The caller's address — a security fix** | The rate limits and the audit log took the **first** `X-Forwarded-For` entry, which the caller writes, so a new made-up address per request escaped every per-client limit. Now `UseForwardedHeaders()` runs first and walks the header from the right through trusted proxies only: loopback, plus `Network:TrustedProxies` (addresses or CIDRs; a bad value refuses to start). `ClientIp.Of` is the one reader; `X-Real-IP` is no longer honoured |
| **Request context** | `IRequestContext` in Core (address, source, app version, request id, user agent). `HttpRequestContext` in the API; `SystemRequestContext` for jobs and service tests. Nothing reads it yet — Phases 1–3 do |
| **Source** | `X-Leash-Platform: web | ios | android` + `X-Leash-App-Version` for the mobile apps; any other value reads `unknown`; `X-Leash-Client: mobile` alone reads `mobile`. **The web app sends no header** — its GETs carry none today, so they need no CORS preflight, and one header on every call would add a preflight to every new URL. A browser is recognised by `Origin` / `Sec-Fetch-Mode` / `Referer`. Reported, never used to grant anything |

**Departure from the approved plan:** the batched request writer moved from
Phase 0 to Phase 1, where the first code uses it. Phase 0 ships no code that
nothing calls, apart from the request context.

### Phase 1 — the request log (what landed)

| | |
|---|---|
| **Recording** | `Http/RequestLogMiddleware`, right after `UseForwardedHeaders`: every `/api/*` call except `OPTIONS` — method, **route template** (`/api/v1/pets/{id}`) and path, redacted query, status, duration, request/response size (from `Content-Length`, so often blank for JSON), user, IP, user agent, source, app version, trace id. Hands the record to `IApiRequestLog`'s bounded queue (10,000, `Telemetry:Requests:QueueCapacity`) and returns. **A full queue drops and counts, never waits**; the count is shown on the Monitoring page |
| **Never recorded** | Bodies, cookies, the `Authorization` header. A query value whose parameter name contains `token`, `pass`, `secret`, `code`, `state`, `key`, `sig`, `auth`, `session`, `cookie`, `jwt`, `otp`, `email` or `phone` becomes `[redacted]` (`QueryRedaction`); values over 200 characters and queries over 1,024 are cut. Tested by searching every stored column for a posted password and a bearer token |
| **Status** | What the client got. A caller that hung up is **499**, not a 500 — the cancellation surfaces as an exception, and the first walk recorded two aborted `GET /notifications` as 500s before this was fixed. An exception that escapes is 500 and still rethrown |
| **Writing** | `Jobs/RequestLogWriter`: waits for work, gathers for a second, then writes in batches of 500 — one transaction each: binary `COPY` into `api_requests`, and the batch summed per (hour, route, method, status class, source) and **added** to `api_stats_hourly` (`leash_add_counts` for the duration histogram), in key order so two servers cannot deadlock. A failed write drops the batch, counts it, and logs a warning. Safe on every instance. `Telemetry:Requests:Enabled` / `:WriterEnabled` (the tests turn the writer off and flush by hand) |
| **Latency** | Ten fixed duration buckets (≤10, 25, 50, 100, 250, 500 ms, 1, 2.5, 5 s, slower) — the same in the raw reads and the summaries, so they sum across hours, routes and servers. **p95 is an estimate**: the bucket where 95% is reached ("95% finished within 250 ms"); past 5 s it is the slowest call |
| **Reads (admin only)** | `GET /admin/monitoring/requests` — newest first, keyset on (`occurredAt`, id), 50 a page (max 100), filters `from` `to` `status` `statusClass` `failed` `method` `route` `userId` `ip` `source` `minDurationMs`; window default 24 h, **max 31 days**; the total stops at 10,000 (`totalCapped`). `GET /admin/monitoring/api-series` — **5-minute** buckets from the raw rows up to 6 h, **hourly** from the summaries up to 8 days, **daily** beyond (max 400 days); quiet buckets are zeros; with the same span before it for comparison, and this server's dropped count. `GET /admin/monitoring/api-routes` — the 50 busiest routes with 4xx, 5xx, avg, p95, slowest. Every read runs under `statement_timeout = 5s`. 403 for every non-admin (D2) |
| **Screens** | **Monitoring** (`/dashboard/admin/monitoring`): range (1 h, 24 h, 7 d, 30 d) and source in one row; tiles for calls, success rate, 5xx and p95, each against the previous span; **Successful requests** and **Failed requests** (4xx under 5xx) as separate charts; **Response time (p95)**; the route table (busiest / most failures / slowest), each route linking into the log. **API requests** (`/dashboard/admin/monitoring/requests`): range, outcome, method and source apply at once, route / user / IP / slower-than on Apply; every filter in the URL; click a row for everything recorded; Newer / Older. Both tabs show for admins only |
| **Charts** | Recharts **3.10.1** (+ `react-is` 19.3.0), pinned, only in the Monitoring page's lazy chunk (412 kB, 117 kB gzipped; the entry chunk unchanged). Colours checked with the dataviz palette validator against the white panel: success is categorical blue; 4xx/5xx the reserved serious/critical pair. The 4xx orange is under 3:1 on white, so its total is in the legend and the chart has a "Show as table" view. An isolated latency point gets a marker (a line with gaps draws nothing for it) |

**Walked** (headless Chrome, `petapp_dev`, my own API and Vite): Priya made
calls from the vets and store pages plus a deliberate 404; Monitoring at 1 h
showed them (31 + 3 + 2 = 36), the failure table, the route table; the request
log listed them newest first, a row opened its detail, "Failures" showed only
4xx/5xx, a bad IP showed "Not an IP address" on the field. At 390 px neither
page scrolls sideways. Tom (support + finance) has no monitoring tabs and the
URL shows "Staff only". No console errors beyond the expected 401/403/404/400
resources. **Every row the walks wrote was deleted** from `api_requests` and
`api_stats_hourly`.

### Phase 2 — errors (what landed)

| | |
|---|---|
| **Server crashes** | `UseExceptionHandler` (inside the request log, so the log records the 500): an exception that escapes is recorded and answered **in the error envelope** — `{ error, requestId }`, the id to quote — never ASP.NET's default body and never anything about the exception. A caller that hung up is not recorded (499). Before this an unhandled exception got ASP.NET's default response and was recorded nowhere |
| **Logged errors** | `ErrorLogLoggerProvider`: anything logged at Error or Critical is captured — inside a request as a `server` error of that route, outside one as a `job` filed under its logger category (the fulfilment job, the outbox, webhook handling). The exception handler's own "unhandled exception" line is skipped (one record per crash), and so is anything logged while the error log writes itself (`ErrorCapture.Suppress`), so a database outage cannot loop |
| **Browser crashes** | `POST /api/v1/client-errors` — public (a crash can happen signed out; the user is attached when there is a session), **30 an hour per client**, validated (the page must be a path on this site), answered 202. The SPA reports from a route error page (replacing React Router's bare "Unexpected Application Error!", with Try again / Go home), `window.onerror` and `unhandledrejection`: at most 10 distinct errors per page load; never an `ApiError` (the request log has it), a network failure, an abort, the ResizeObserver notice, an opaque cross-origin "Script error." or an extension's error. The page is filed under its template (`/booking/b12` → `/booking/{id}`) with its query redacted |
| **Scrubbed** | Before anything is stored, every message, stack, path and metadata value loses email addresses (`[email]`), bearer tokens, JWTs, the value after a secret-sounding name (`password=`, `token:`, `apiKey=`…) and long hex/base64 runs; then it is cut (message 2,000, stack 8,000). Tested by searching every stored column for a password, a token and an email |
| **Grouping** | The fingerprint is origin + type + the first frame **in our code** (`Leash.…`; for the browser `function@file`) + route. Not the message, line numbers, async state-machine numbers or a bundle's content hash — so one bug stays one problem across ids, builds and browsers. With no stack, the message with anything containing a digit folded. The title is the latest wording |
| **Status** | open → resolved / ignored → open. **A resolved problem reopens by itself** when it happens again *after* the resolution (an occurrence queued before the fix does not undo it); an ignored one keeps counting and stays quiet. Each change is audited in the same transaction (`error.resolve`, `error.ignore`, `error.reopen`); setting the status it already has changes and audits nothing |
| **Writing** | Queued like the request log (2,000, drops and counts), written by `Jobs/ErrorLogWriter` a second later: the occurrences and one additive upsert per problem, in fingerprint order. `Telemetry:Errors:Enabled` / `:WriterEnabled` / `:QueueCapacity` |
| **Reads (admin only)** | `GET /admin/monitoring/errors` (status, origin, title text, last-seen window; last seen first; keyset; capped total), `GET /admin/monitoring/errors/{fingerprint}` (the problem, signed-in users hit, occurrences newest first, keyset), `PATCH …/{fingerprint} { status }` (throttled like every console write). 404 for an unknown problem |
| **Screens** | **Errors** tab (`/dashboard/admin/monitoring/errors`): Open / Resolved / Ignored / All, origin, search; each problem with its origin, route, last and first seen, count and status. A problem's page: Resolve / Ignore / Reopen, occurrences, users hit, first/last seen, the latest message and stack, every occurrence expandable to its own (and a browser's component stack). Admin only |

**Walked** (headless Chrome, `petapp_dev`, my own API and Vite): a signed-out
visitor on `/vets?token=…` threw two identical TypeErrors from timers and an
unhandled rejection mentioning an email; three reports went out, the two
TypeErrors were one problem, the token showed as `token=[redacted]` and the
email as `[email]`. Priya resolved the TypeError (audited); the second run's
crash reopened it by itself. 390 px: no sideways scroll. Tom has no Errors tab
and the URL shows "Staff only". No console errors beyond signed-out `/me` 401s.
**Everything the walks wrote was deleted** (error rows, request rows, the two
audit rows, the walk's rate-limit hits).

### Phase 3 — activity (what landed)

| | |
|---|---|
| **Recording** | `IActivityLog.RecordAsync(entry, scope)`: **the scope is required**, so an action and its row commit together or not at all; never queued. Stamped with `Ids.Now()` and, from `IRequestContext`, source, request id and the caller's address. **A system actor's row carries no address**: an expired checkout swept up during another customer's checkout is not that customer's doing, though the row keeps the source and request id it rode in on. An address that does not parse is dropped, never failing the action |
| **The catalogue** | 74 actions in `Models/Enums/ActivityActions.cs`, each a typed constant carrying its category (so a row cannot be misfiled) and a label (the filter). auth (signed up, in, out; email verified; password reset; Google linked; guest claimed); booking and appointment (requested, including the guest's, plus every status move, reschedule, and the visit summary as `appointment.completed` with `withSummary`); availability saved (days opened, closed, open, range); profiles (fields sent, never values); pets and health records (the record's type, never its content); orders (placed, paid, cancelled, moved, refunded); membership (started, past due, ended, invoice paid as the system; cancelled and resumed by the member); adoption (listing drafted, edited, status; application submitted, under review, approved, rejected, withdrawn; fee paid; completed); message sent and review posted (never the text); and every audited staff action as `admin.<audit action>` |
| **Who, to whom** | `actorRole` is the capacity: owner, caretaker, vet, shelter, staff, guest, system. Account-level actions (signing in, a pet, one's details) take the account's own role, worked out **in the INSERT** from the user row (staff, vet, caretaker, shelter, else owner), with no extra query. `subjectUserId` is the other party, the owner a vet declined, so a user's timeline shows what was done to them; never the actor again |
| **Names, and deletion** | The stored summary is a template (`{actor} declined {subject}'s appointment`); **the names are filled in when the log is read**, from the users table. Deleting an account scrubs its name to "Deleted account", and with this that name leaves every row it appears in, a table kept forever included. Deletion also **clears the address on every activity row the account is in, as actor or subject**, its own deletion row included, in the deletion's transaction; the rows and the rest of their metadata stay (owner, 2026-11-28) |
| **Staff actions** | `IAuditLog.RecordAsync` writes the audit row **and** its `admin.*` activity row in one transaction (the caller's, or one it opens). An audit action with no catalogue entry throws, so the staff action rolls back rather than going unrecorded. The activity row leaves out what staff typed (`note`, `reason`) and before-images; the audit log keeps them, as before |
| **A staff refund** | The audit entry now commits **in the ledger's own transaction, beside the pending refund row, before the provider is called** (`IPaymentLedger.RequestRefundAsync(…, recordInside)`). If the audit or activity write fails, the refund row rolls back, the provider is never asked, and the admin gets an error and can retry. It records the request; how it ended is on the refund row. A refund the provider refuses is therefore now audited too (it was not) |
| **Writes given a transaction** | Sign-in (last login + `user.signed_in`, `AuthService.RecordSignInAsync`), sign-out (refresh tokens + `user.signed_out`, `AuthService.SignOutAsync`), user details, pet create, membership resume. Order moves record through the one chokepoint, `OrderLifecycle.MoveAsync`, with `OrderMove.By` naming the customer or ops (null is the system) |
| **Not recorded** | Reads, and **failed attempts** (a refused login, a 409): they are in the request log, and recording failures in a table kept forever would let a brute-force attack fill it. Also deliberately not: token refresh, forgot-password and resend-verification (send mail, change nothing visible; forgot-password is anonymous), marking notifications or messages read, the order quote, the billing portal, the client-error intake; the webhook is not an action itself, its reconcilers record what they apply. Listed with reasons in `ActivityCoverageTests` |
| **The coverage test** | Every `POST` / `PATCH` / `PUT` / `DELETE` on every controller, by reflection, is either mapped to the actions it may record or listed as an exception with its reason. **A new endpoint in neither fails the build's tests**, and so does a catalogue action nothing records |
| **Reads (admin only)** | `GET /admin/monitoring/activity`: filters user (**as actor or subject**), role, category, action, target type + id, source, window (default 7 days, max 366); keyset on (`occurredAt`, id); 50 a page (max 100); total capped at 10,000; `statement_timeout` 5 s. The user filter is two index scans (as actor; as subject **and not actor**) each cut to a page and merged, so no row can appear twice and the keyset stays a strict order. `GET /admin/monitoring/activity/actions`: the catalogue. 403 for every non-admin, the admin user page's query included |
| **Screens** | **Activity** tab (`/dashboard/admin/monitoring/activity`, between Errors and API requests): window, kind, action, acting-as and source in one row; a user box taking an id or an email (looked up through `/admin/users?q=`, one match taken, several offered); every filter in the URL; a timeline grouped by day with a tint per kind; a row opens to who, to whom, metadata, IP, source and request id. Targets link where an admin can open them (an order, an account); a booking, appointment or pet filters the log to "everything about it", since those pages are for the people involved. The admin **user page** has an Activity section (the last 30 days, 10 shown, a link to the rest), **admin only** like the rest of the area: support can open the page but not the section, and the API refuses them the same query |
| **Schema** | None: `activity_events` came with 006 |

**Walked** (headless Chrome, `petapp_dev`, my own API and Vite): Maya added,
edited and deleted a pet; Priya saw it on the timeline with the sign-ins, filtered
by kind (only pet rows), by email (resolved to u1, the chip naming Maya Chen),
opened a row (IP, source, request id, `weightLbs`), narrowed to that pet (its
three actions), saw an unknown email reported, and saw the section on Maya's
user page. 390 px: neither page scrolls sideways. Tom (support + finance) has no
Activity tab and no section on the user page; Tom, Rosa (ops) and Maya get 403
from the API and "Staff only" on the URL. No unexpected console errors. **Every
row the walks wrote was deleted** (activity, request and hourly rows, the walk's
sign-in rate-limit hits); the four accounts' last-sign-in times moved.

### Phase 4 — the business charts (what landed)

| | |
|---|---|
| **The definitions** | Everything counts by **when it was booked** (`createdAt`) in the window: a start time would put next month's visits in this month, and nothing records when work was completed. **Booked**: bookings and vet visits, declined and cancelled left out unless the toggle includes them. **Earned**: completed work at the price recorded on the row. Vets are paid offline and completed counts as paid, as the vet dashboard counts it; caretakers are not charged through Leash either, and the chart says so. **Spent**: payments through Leash (store, Leash Plus, adoption fees) in a settled status, less refunds, stacked on the owner's completed care settled offline. The settled statuses are now one shared rule (`PaymentStatuses.Settled`), used by the owner dashboard and the Overview alike |
| **Read (admin only)** | `GET /admin/monitoring/business?from&to&includeCancelled`: the tiles (bookings, vet visits, completed care value, Leash takings net of refunds) for the window and the same span before it, and six top-10 boards: owners who book most, vets and caretakers booked most, vets and caretakers who earn most, owners who spend most (two parts and the total). Ties by name, then id. Window default 24 hours, max 400 days; one read transaction under `statement_timeout = 5s`. Integer cents throughout; the web app divides by 100 in `formatCents` / `formatCentsCompact` only |
| **Indexes — `007`** | `bookings`, `vet_appointments` and `payments` gain an index on `"createdAt"`. On a scratch database (1M bookings, 1M visits, 500k payments over two years, rows in time order), a 30-day window: bookings count 104 → 6–10 ms, owners who book most 184 → 37 ms, vets who earn most 90 → 11 ms, takings 79 → 4 ms. `payments` needed its own: `(userId, createdAt)` cannot serve a filter on time alone. Applied to `petapp_dev` and `leash_review`; `petapp.sql` regenerated from a scratch database; `verify.sh` identical |
| **Screens** | A **Bookings and money** section under the API charts on the Monitoring page, on the page's time range (the source filter does not apply to bookings), with an *Include declined and cancelled* checkbox kept in the URL. Four tiles against the previous span; five single-series boards (horizontal bars, categorical blue, no legend box since the title names it); the stacked spend chart (blue through Leash, orange settled offline) whose legend is also a toggle per part, never both off, the ranking kept by the total. Each board has a caption saying what is counted, a hover tooltip and a **Show as table** view; **every bar and every name opens that person's Activity**. Colours checked with the dataviz palette validator against the white panel: ΔE 24.7 under protanopia, both at least 3:1. Recharts stays in the monitoring page's chunk (the entry chunk unchanged at 410.94 kB) |

**Walked** (headless Chrome, `petapp_dev`, my own API and Vite, with eight
`walk4-` rows dated this week): Priya at 1280 saw every tile and board; Maya
Chen led the owners who book (table view, her name linking to her activity);
the checkbox raised Daniel Reyes from 1 to 3 bookings and went into the URL;
each spend part switched off (never both); a bar opened that person's
activity. The endpoint answered in 10–70 ms round trip. 390 px: no sideways
scroll. Tom gets 403 and "Staff only". No unexpected console errors. The walk
found that the checkbox lagged its click (its state came only from the URL,
which the router applies a moment later); it now answers at once. **Every row
the walk wrote was deleted** (the `walk4-` rows, activity, request and hourly
rows, the sign-in rate-limit hits).

Two small things left as they are: a spender with nothing settled offline has
a square end on their blue segment (Recharts rounds per series, not per bar),
and the spend axis can tick at uneven dollar steps.

### Phase 5 — the load test, the walk (what landed)

**The load database** (`leash_load`, built from `petapp.sql` + `R001` + `D001`,
its foreign keys dropped; dropped again at the end, 7.8 GB). Partitions made
with `leash_ensure_partition` (36 request days, 15 activity months); every
table filled with `generate_series`, **rows in time order** as real ones
arrive, then `VACUUM ANALYZE`:

| | Rows | Shape |
|---|---|---|
| `api_requests` | **10.0M in the last 30 days** (+2 older days for the job to drop, +5,000 strays in the default partition) | ~14k an hour on a daily curve (peak 3× the trough); 60 routes, the top 5 ~60% and 20 under 0.1%; GET 85%; 2xx 93%, 304 1%, 4xx 5.5%, 5xx 0.5%; log-normal durations by route (median 4–180 ms, tail to 30 s); 35% anonymous, signed-in calls a power law over 20,000 owners (the busiest 2.4% of all traffic); web 80 / ios 10 / android 8 / unknown 2 |
| `api_stats_hourly` | 3.45M over 13+ months | the 30 days summed from the raw rows as `RequestLogWriter` sums them; the 12 months before, that shape shifted back and scaled down |
| `activity_events` | **1.99M over 12 months** | the busiest month 3× the first; auth 40%, booking 15%, appointment 12%, message 12%, pet 8%, order 5%, the rest 8% (54 real actions); a busiest user acting in 55k rows and subject of 15k |
| errors | 300 problems, 55,500 occurrences over 100 days | the worst problem 27k occurrences; server / browser / job 50 / 40 / 10; open, resolved and ignored |
| business | 1M bookings, 1M visits, 500k payments over two years; 20,000 owners, 1,000 caretakers, 500 vets | completed 55%, declined and cancelled 15% |

**Every monitoring read** — the repositories' SQL under `EXPLAIN (ANALYZE,
BUFFERS)`, then through a Release build of the API pointed at `leash_load`
(1 warm-up, median of 5, round trip). 64 reads; those that moved or matter:

| Read | Before | After |
|---|---|---|
| requests: 24 h, 31 d, page 2, failed, 5xx, a user, an IP, a busy route | 4–12 ms | 4–10 ms |
| requests: a rare route, 24 h / 31 d | 249 / 771 ms | **3 / 8 ms** |
| requests: a route + 5xx, 31 d | 771 ms | **21 ms** |
| requests: method DELETE, 7 d / 31 d | 152 / 553 ms | **4 / 8 ms** |
| requests: slower than 2 s (24 h) / 5 s (31 d) | 103 / **4,896** ms | **6 / 11 ms** |
| requests: source unknown (2%), 31 d | 82 ms | 82 ms |
| chart: 1 h / 6 h (raw rows) | 10 / 39 ms | 8 / 37 ms |
| chart: 24 h / 7 d / 30 d (summaries) | 63 / **3,909 / 4,947** ms | **15 / 93 / 256 ms** |
| chart: 30 d, one source | 1,251 ms | **128 ms** |
| chart: 400 d (the API's maximum; the page offers 30 d) | over the 5 s timeout | 1,063 ms |
| route table: 24 h / 7 d / 30 d | 50 / 771 / **3,388** ms | **10 / 77 / 133 ms** |
| errors: every list filter, page 2 | 2–3 ms | 2–3 ms |
| a problem's page (27k occurrences; users affected is a count over all of them) | 34 ms | 35 ms |
| activity: 7 d, 366 d, category, a rare action, target, source, a busy user (7 d / 366 d), page 2 | 4–14 ms | 4–14 ms |
| activity: acting as staff, 366 d | 162 ms | **6 ms** |
| activity: a busy user + category, 366 d | 114 ms | 110 ms |
| activity: the busiest user + a role they never act in, 366 d | 347 ms | 342 ms — the one list read over target, left (below) |
| business: 24 h / 7 d / 30 d | 25 / 65 / 236 ms | 23 / 61 / 225 ms |
| business: 400 d (the API's maximum; the page offers 30 d) | 3,118 ms | 2,999 ms |

**Fixed by the query's shape — the charts.** The summary series and the
route table unnested every hourly histogram in a CTE and picked each
bucket's back out with a correlated subquery. The planner ran that as a
rescan of the whole (spilled-to-disk) CTE **per bucket**: 7 days 2.2 s, 30
days 3.1 s, 400 days **268 s** in `EXPLAIN`, so at this volume the 30-day
Overview hit the 5 s timeout and failed. Now one grouped pass adds the
histograms element by element (`sum("durationBuckets"[k])`, built from
`LatencyBuckets` like the raw read's `HistogramOf`), with `SET LOCAL work_mem
= '32MB'` in the read's own transaction so the grouping stays in memory
(4 MB spilled: 430 → 120 ms for 30 days). Same results; the existing
series, p95 and route tests cover it.

**Fixed by indexes — change script `008`.** Filters no index served walked
the time index through every day of the window, and the capped count read
the whole window when under 10,000 rows matched: `api_requests
("routeTemplate", "occurredAt" DESC) INCLUDE (method, status)` (the route
table's link, route + method, narrowed to failures is counted from the
index alone), `api_requests (method, "occurredAt" DESC)`, `api_requests
("durationMs", "occurredAt" DESC)`, `activity_events ("actorRole",
"occurredAt" DESC)`, `api_stats_hourly (source, hour)`. 10–19 MB per day's
partition each for the request indexes (~1.2 GB at 10M requests; gone when
the day is dropped), 24 MB for the summaries'. Applied to `petapp_dev` and
`leash_review`; `petapp.sql` regenerated from a scratch database; `verify.sh`
identical. `deploy/README.md` has how to build them without blocking writes
on a big server.

**Left as they are, with the reason:**

- *The busiest user + a filter matching none of their rows* (342 ms): the
  page reads every row of that user's year through the actor and subject
  indexes to find nothing. 70k rows is an extreme account; the read stays
  well inside the 5 s timeout. Covering it means rebuilding two indexes on
  a table kept forever — not worth it at this size.
- *The 30-day chart* is 256 ms median (330 ms slowest of five): two reads
  (the window and the span before, for the tiles' comparison) of ~250k
  summary rows each. At three times this traffic it would pass 300 ms; the
  step then is a daily summary table beside the hourly one.
- *400-day reads* (chart 1.1 s, business 3.0 s): the API accepts them, the
  page never asks for more than 30 days. Inside the timeout.

**The maintenance job on 10M rows**: dropped a day's partition (337k rows,
170 MB, eight indexes) in **11 ms** inside the job (`Npgsql.Command` log),
and **44 ms** by hand with the same statements, commit and file unlink
included. The same run deleted 5,564 errors past 90 days, 121,318 hourly
summaries past 13 months in 25 batches of 5,000 (slowest 204 ms) and the
5,000 strays; the whole run under a second.

**Walked** (headless Chrome, `petapp_dev`, my own API on :5001 and Vite on
:5173 — yours were not running — with eight `walk5-` rows dated this week
and one `walk5-err` problem): Priya at 1280 and 390 px on Monitoring
(Bookings and money: 3 bookings with the declined one left out, 2 visits,
$345.00 completed care, $65.99 takings net of a $10 refund — each checked by
hand), Errors, the problem's page, Activity, API requests and Maya's admin
user page with its Activity section: everything renders, no sideways scroll,
no console errors. Tom (support + finance), Rosa (ops) and Maya (customer):
"Staff only" on every monitoring page at both widths and 403 from all seven
monitoring reads; Tom opens Maya's user page (support) without its Activity
section; Rosa and Maya get "Staff only" there too. The only console errors
are those expected 403s. Priya was also walked against `leash_load` (2.3M
calls in the 7-day view, the 50-route table, full leaderboards): the same.
*Harness note*: headless Chrome's renderer crashed when one signed-in
session went from the 1280 to the 390 px pass (Tom, Rosa, Maya, never
reproducible opening the page directly; heap, DOM and request count flat
over 12 s), so each account's 390 px pass ran as its own session. **Every
row the walk wrote was deleted** (`api_requests`, `api_stats_hourly`, the
seven sign-ins in `activity_events`, the error rows, the `walk5-` rows, the
seven `signin:client` rate-limit hits) and the four accounts' last sign-in
times put back. `008` stays on `petapp_dev`, intended.

---

## 3-G. Guest booking (2026-11-08)

Somebody without an account can book a caretaker or a vet. Signed out, **Book**
goes to the login page as before, which now also offers **Continue as guest**:
the same booking form, with "Your details & your pet" in place of choosing a
pet, and a box — *Save my details and create a Leash account*. Ticked, they
are emailed a link to set a password; setting it activates the account with
the booking and the pet already in it. Three commits: the calendar rule
(`93e9fa4`), the API (`2115c01`), the screens and these docs.

### The calendar rule — for everyone, not only guests

Before this nothing on the server read a provider's published days; the vet
form only offered published hours and the caretaker form showed none. Now
`POST /bookings`, `POST /appointments` and both guest routes refuse a time
outside the calendar with **409 `code: "not_available"`** (`Services/PublishedHours.cs`):

| | |
|---|---|
| **A vet visit** | Inside one published set of hours — or, over midnight, in a set running to midnight followed by one starting at 00:00. A set ending **23:59 runs to midnight** (the editor cannot say 24:00) |
| **A caretaker booking** | The drop-off in open hours on its day (from opening, before closing); the pick-up in open hours on its day (opening to closing, both included). Days in between are not read |
| **The zone** | Hours are local clock times and the server knows no zone, so each request carries **`utcOffsetMinutes`** (−840…840, absent = UTC) — the browser's offset at the start. A wrong offset only moves which of the provider's own hours are checked; they still accept or decline |
| **The caretaker form** | Now shows the caretaker's calendar ("When?"); picking a day fills the start with its first open hour; a time outside the hours is said on the form before sending |
| **Tests** | Suites that book now publish days first (`Infrastructure/Calendars.cs`); the vet helpers book at 10:00 UTC rather than "now + 3 days" so they never straddle midnight |

### Endpoints

| | |
|---|---|
| `POST /guest/bookings` | `{ guest: { name, email, phone }, pet: { name, species, breed, sex, dob, weightLbs, allergies?, behaviorNotes? }, booking: { caretakerId, serviceType, startDateTime, endDateTime, notes?, utcOffsetMinutes }, saveAccount }` → **201** `{ booking: { id, status, serviceType, startDateTime, endDateTime, priceTotal }, caretakerName, petName, accountEmailSent }` (+ `devLink` in development). No user id, pet id or session |
| `POST /guest/appointments` | The same with `appointment: { vetId, mode, reason, symptoms?, startDateTime, endDateTime, notes?, utcOffsetMinutes }` → **201** `{ appointment: { id, status, mode, startDateTime, endDateTime, fee }, vetName, petName, accountEmailSent }` |
| Refusals | 400 per field (`guest.email`, `pet.dob`, `booking.utcOffsetMinutes`…); 404 unknown provider; 409 `account_exists`, `not_available`, the lead-time shape (`isMember: false`), and the signed-in failures (service, species, mode); **429** |
| `POST /auth/set-password` | `{ token, password }` → **200** the login response, signed in. **400** for a used, expired, made-up or wrong-kind token |
| `GET /bookings/{id}`, `GET /appointments/{id}` | For the caretaker or vet only, and only while the owner is a guest: **`guestContact: { name, email, phone }`** (absent otherwise) |

### The rules

| | |
|---|---|
| **What a guest is** | A user row, status **`guest`** (box unticked) or **`pending`** (ticked, link not yet used), with no password, roles `[owner]`, sign-up's default address. No schema change: `users.status` and `verification_tokens.type` are text |
| **They cannot sign in** | No password hash (the login fails), login refuses any status but active, and the session validator does too. **Google is refused** (`OAuthFailure.FinishSetup` → `/login?error=FinishSetup`): an account with no password is normally linked on sight, and a guest has none |
| **One transaction** | `GuestBookingService`: find or create the guest → a new pet → the booking through `IBookingService.CreateInAsync` / `IAppointmentService.CreateInAsync` (the signed-in rules by the same code — those services' `CreateAsync` now wrap them) → the guest's notice (`booking_requested` / `appointment_requested`) → a set-password token if pending → commit. Any refusal rolls back the guest and the pet. Then the email, best-effort: a mail outage never undoes a booking |
| **An email with an account** | Active or suspended → 409 `account_exists` ("log in to book"), suspended reading the same. Sign-up already reveals a taken address, so this reveals nothing new |
| **Nothing typed is trusted** | A reused guest row keeps the name and phone it has. **An unclaimed guest's pets are never reused** — each booking makes a new pet. Reusing by name would let anyone who knows a guest's email and pet's name book a vet for that animal and hand the vet its health record (owner's decision, 2026-11-08). Once claimed the email is an account's, the guest route refuses it, and they choose their pet signed in |
| **Ticking the box later** | guest → pending, conditionally; not ticking never downgrades a pending account. Every booking by a pending guest sends a fresh link |
| **The link** | 32 random bytes, stored hashed, **single-use**, **7 days**, a new one replacing the old (the repository deletes the previous in the same write). Spending it sets the password, `status = active`, `verified = true` and the session watermark in one statement **conditional on the account still being guest/pending with no password** — so a leftover link is never a password reset for an active account |
| **The bookings come with it** | Nothing moves: they were written against this user id, and so were the pets and the bell notices |
| **Other ways in** | Forgot-password for a guest/pending email sends the **set-password** link (same 200 either way). Sign-up with one answers **409 `finish_setup`** and sends it |
| **Emails** | The outbox now delivers to guest and pending accounts (still skipping suspended and deleted). Their emails link to **`/forgot-password?setup=1`** ("set a password to see it on Leash") rather than a page that needs a session |
| **Rate limits** | Per client 5 an hour and 20 a day (both routes together), per email 3 an hour; set-password 10 an hour per client. Counted before anything is read or written |
| **Staff** | "Reactivate" refuses a guest (active with no password is an account nobody can reach); the console's status filter takes `guest` and `pending` |
| **Providers** | The booking and appointment pages show a "Guest booking" card with phone and email while the owner has no account — a guest cannot read messages |

### Screens

| | |
|---|---|
| `/login` | **Continue as guest** when `callbackUrl` is `/booking/new` or `/vets/book`; a hint "Booked as a guest? Use Forgot password" for everyone |
| `/booking/new`, `/vets/book` | `RequireAuth allowGuest`: `guest=1` lets a signed-out visitor through. `components/guest/GuestDetailsForm` (rules in `guestDetails.ts`, server issues mapped onto its fields); `account_exists` shows "You already have a Leash account — log in to book" |
| `/booking/requested` | The guest's confirmation, from navigation state (a reload shows a generic version): what was asked, "check your email" or "set up my account" |
| `/set-password?token=` | Choose a password → signed in → `/dashboard`. A dead link offers a new one |
| `/forgot-password?setup=1` | The same form, worded for a guest |

### Departures from the approved plan

- **The "save my details" box starts unticked** — an account is something the
  guest asks for.
- **A vet visit must sit inside a published set, not equal one.** The form
  offers whole sets today, so nothing changes for it; a clinic splitting its
  hours into shorter visits later would not need the rule changed.
- **The guest card is on the booking and appointment pages only**, not the
  dashboard's day panel: the list reads would need a join for every row. The
  day panel links to the booking page, which has it.

### Not done (out of scope, as agreed)

CAPTCHA; cleaning up guests who never claim; more than one pet per guest
booking; guest store checkout; guest messaging; two bookings for one slot.

**Walked** (headless Chrome, `petapp_dev`, my own API and Vite): signed out,
`/vets/book?vetId=v1` went to the login page, **Continue as guest** opened the
form; a visit with the box ticked → `/booking/requested` "check your email" →
the set-password link → signed in on the dashboard with the pet there; the same
link again → "expired". With Liam's days opened temporarily: a guest walking
booking without the box → "want to keep track of it?"; Maya's email as a guest
→ the log-in banner; Liam's booking page showed the guest card with phone and
email; Dr Ruiz's page for the claimed guest showed none. Maya signed in saw the
caretaker calendar, a 07:00 drop-off flagged, picking a day filled open hours.
No sideways scroll at 390px. The first attempt picked tomorrow and got the
24-hour 409; a rerun hit the 5-an-hour limit — both the rules working. No
console errors; no unexpected failed calls. **Everything the walk wrote was
deleted afterwards** (5 guests with their pets, bookings, visits, notices and
tokens; Liam's temporary days; the guest rate-limit counters) and c1's and
v1's response rates restored.

---

## 3-AV. Publishing availability (2026-11-08)

Owners can book a vet or caretaker only on a day the provider has published,
at the hours published. **Nothing let a provider publish** — the API took
`availability` on the profile PATCH (replace-whole), but no screen sent it, in
this build or the reference. So every published day was still the seed's July
2026, and the booking calendar, which only laid out those days with no months
to move between, showed a stale July.

| | |
|---|---|
| **The editor** | `components/AvailabilityEditor.tsx`, an "Availability" section on `/dashboard/vet-profile` and `/dashboard/caretaker-profile` (the dashboard strip links to `#availability`). Pick days on a month (several at once, or "Select weekdays"), set one or more sets of hours, open or close them; or **repeat a weekly pattern** for 4–52 weeks. Picking one open day loads its hours to edit. Nothing is sent until **Save availability**, which replaces the whole calendar with every day from today on — past days are dropped, so a calendar never outgrows the bound. Unsaved changes warn on leaving. Up to 12 months ahead. Shown once the profile exists; the profile form itself still never sends availability, so saving it leaves the calendar alone (tested) |
| **The rules** | `lib/availability.ts` mirrors the API: real clock times (`24:00` and `09:75` are not), each set ends after it starts, no two overlap (end-to-start is fine), at most 12 a day. The API's `AvailabilityDayValidator` now enforces the same — before, `25:00` and overlapping hours were accepted — and a save is bounded at 400 days, for vets and caretakers alike |
| **The booking calendar** | `AvailabilityCalendar` is a month grid with previous/next, starting at the selected day's month or the first month with something open, never before this month or beyond the 12-month horizon. Published days with hours are pickable; past days are not; a published day with no hours reads "Booked". With nothing open from today on, it says so. The same component is on the vet and caretaker profile pages |
| **Vet booking times** | The booking flow built each instant as `${date}T${time}:00.000Z` — the reference's — so a "09:00" slot was booked for **09:00 UTC** and the appointment page then showed it in the owner's zone (2:00 PM at UTC+5). It now reads the slot in the owner's zone (`fromDateTimeInputs`). Assumes owner and clinic share a zone, which a local marketplace does; the clinic's zone is not stored anywhere |

**Walked** (headless Chrome, `petapp_dev`): Dr Ruiz from the dashboard strip
landed on the editor; "Repeat every week" filled Mon–Fri for 8 weeks (40 days),
a Saturday clinic 10:00–13:00 on December 5, an overlap showed its message and
disabled opening; saved → 41 open days. Maya's `/vets/book?vetId=v1` opened on
November with those days open and their hours as slots; December showed the
Saturday; `/vets/v1` showed the same. A 09:00 booking on November 10 was stored
as 09:00 local (04:00 UTC). **The test appointment was deleted and v1's
response rate recomputed; Dr Ruiz's new published days were kept**, so
`petapp_dev` has a bookable vet.

---

## 3-D. The dashboards — client round (2026-11-08)

The client reviewed the dashboards and asked for the vet's and caretaker's to
be one layout, with the owner's sharing its top half. Vet, caretaker and owner
are done; **the shelter dashboard is untouched**, waiting on the client's
brief. The defaults below were the owner's choices on 2026-11-08.

| | |
|---|---|
| **Layout (vet and caretaker)** | Three cards → requests → schedule → **Upcoming**, a row of cards (four across, "Next up" marked; one slim line when there is nothing) → **Calendar** at full width, the selected day's panel floating under it → past → the listing, small, at the foot (`ProfileStrip`, replacing the "Your clinic" panel). The weekly availability grid is gone; published days are shaded on the calendar instead, and the day panel lists their hours |
| **Layout (owner)** | Three cards → the same Upcoming and Calendar with bookings and vet visits together → everything the owner had before (pets, visits and deliveries in flight, store picks, bookings) |
| **Why stacked** | The first cut put the list beside the calendar; empty, it was a tall blank box next to a full month, and the dashboards looked different depending on how busy each person was (the client's feedback, 2026-11-08). Stacked, the shape is the same busy or quiet, and the calendar has the width to label each day — "9:00a Biscuit", "+2 more" — from `sm` up; phones keep a dot per engagement. Only the weeks the month spans are drawn |
| **How it moves** | Opening from a day: the pressed day box lifts off and **flies down into the panel** — growing to its size, ink turning to white — while the space opens beneath in step; then the real panel and its entries fade in under it. The selected-day highlight glides from day to day; a pointer on the panel's top edge aims at the day's column and glides with it. Switching days keeps the panel open: the height follows the content and the content slides in from the direction of travel. Same day again folds it away. No bounce anywhere (the app's motion vocabulary); with the OS's reduced-motion setting there is no flight |
| **The day panel** | Opens under the calendar and scrolls itself into view when it opens off-screen — by no more than it takes, and again once its content has loaded, since a panel that opened as a skeleton can grow past the bottom. A panel already in view does not move the page. Pressing an Upcoming card jumps the calendar to that day and opens it the same way |
| **The cards** | Counted by the API over every row (`GET /vets/{id}/stats`, `/caretakers/{id}/stats`, `/me/stats`), gated like the list beside them. **Total** = requested, confirmed/accepted, in progress, completed (declined and cancelled were never work). **Upcoming** = live and not over before the viewer's today — the client sends `from` (local midnight), clamped server-side to within 26 h so it cannot count history. **Earned** = the recorded price of *completed* work; bookings and visits are **not charged through Leash**, so the card says "settled with the owner, not through Leash". **Spent** (owner) = what the ledger captured less refunds — store, Leash Plus, adoption fees — never the quoted price of care |
| **The calendar's reads** | The four list routes take `from`/`to`/`status`: with `from` they return the rows that *overlap* the window, soonest first, still keyset cursor pages (`ScheduleWindowSql`). Without `from` they are unchanged. `to` without `from`, `to ≤ from`, a status from the other vocabulary (`accepted` on appointments) or `status` without `from` is a 400 in the envelope. The calendar reads the visible six weeks, active statuses only (declined/cancelled are left off); the upcoming list merges sources across cursor pages without breaking order |
| **Reschedule** | `POST /appointments/{id}/reschedule { startDateTime, endDateTime }`. **The vet only** (owner 403, anyone else 404); **requested or confirmed only** (409, checked before the actor); the new start must be in the future (400); no lead time (the clinic is choosing). The status does not change, so the owner can still cancel. Written conditionally on the status (a racing cancellation wins), and the owner's notice — new kind `appointment_rescheduled`, in-app and by email through the outbox — commits with it. The notice carries no time: the server does not know the owner's zone, and the appointment page shows it in theirs. Same time again is a no-op that tells nobody. A **Reschedule** button on the vet's rows, the day panel and the appointment page |
| **No schema change** | `notifications.kind` is text. `db/changes` still ends at 005 |

**Walked** (headless Chrome, `petapp_dev`): Dr Ruiz's cards, July 12 on the
calendar showing a3 with Maya, Biscuit, the fee, the notes and her open hours;
rescheduled a3 from the day panel to the 20th of next month → it appeared in
her upcoming list and Maya's, and Maya's bell had "Your vet appointment has a
new time". Elena's July 20 showed Tom's boarding that began on the 18th. Phone
width: list above calendar. No console errors; the only failed calls were the
expected signed-out `401 /me`. **a3 and the notice were restored afterwards.**

---

## 3-M10. M10 — adoption (2026-10-18)

Shelters list animals; people apply; the shelter approves one; the applicant
pays the fee through the ledger; the shelter completes the adoption and the
animal moves to its new owner **with its whole health record**. Staff can put
it back.

| | |
|---|---|
| **Endpoints** | `GET /shelters/search`, `GET /shelters/{id}`, `GET`/`PATCH /users/{id}/shelter-profile`; `GET`/`POST /adoptions/listings`, `GET`/`PATCH /adoptions/listings/{id}`, `PATCH …/{id}/status`; `GET`/`POST /adoptions/applications` (`?as=shelter` for the queue), `GET …/{id}`, `PATCH …/{id}/status`, `POST …/{id}/payment`, `POST …/{id}/complete`; `POST /admin/adoptions/{id}/reverse` |
| **Screens** | `/adopt`, `/adopt/:id` (with the application form), `/adoptions/:id`, `/shelters/:id`, `/dashboard/shelter-profile`, and the shelter view of `/dashboard` — each a port of the reference screen. The `/adopt` placeholder and `ComingSoonPage` are gone |
| **R6 — the transfer** | `IAdoptionRepository.TransferPetAsync` is **the only code that moves `pets."ownerId"`**, and it moves `ownedSince` in the same statement, conditional on the old owner still owning the animal. That one write severs every caretaker and vet the previous household engaged (M2's predicates read `ownedSince`), and the records never move — they are keyed on the pet. Two concurrent completions: exactly one wins (tested). Reversal uses the same statement the other way |
| **R5 — the fee** | `POST …/payment` creates an intent keyed by the application id and a `payments` row (`kind = adoption_fee`, `adoptionApplicationId`); the demo provider settles inline through `ApplyIntentStateAsync`, Stripe through the webhook — **no new branch in the ledger or the webhook**. Applicant only, approved only; a $0 fee has no payment at all; a second call reuses the intent; a double click loses to the unique column and gets the same intent back |
| **Refunds** | Rejecting or withdrawing an *approved* application relists the animal and refunds a paid fee through `IPaymentLedger` (after the commit — the ledger calls the provider). **Reversal never refunds** — as the reference: whether the fee comes back is between a shelter and a person |
| **R7 — live engagements** | Completing is refused (409, `code: "live_engagements"`, with `bookingIds` and `appointmentIds`) while any booking or vet appointment for the animal is requested, accepted/confirmed or in progress. The dashboard names that, asks, and retries with `force: true`, which cancels each one **through its own status machine** as the shelter (the owner of record), so the other party is told. See the interpretation below |
| **R8 — reversal** | Support staff (admin passes), throttled like every admin write, **audited as `adoption.reverse` in the same transaction**, the adopter notified. The application becomes `rejected` with the reason as its note; the listing goes back to `available` |
| **R9** | Shelters have `responseRatePct` only, written by `ReputationService.RefreshShelterResponseRateAsync`: an application is answered once it is under review, approved, rejected or completed; a withdrawal counts as neither |
| **The machines** | Listings: draft → available → pending → adopted, with withdrawn, and adopted/withdrawn → available to relist. Applications: submitted → under review → approved → completed, with rejected and withdrawn. The shelter decides; the applicant may only withdraw; `completed` is reachable **only** by completing — a status write of `completed` is a 400. One approval per listing. Approving takes the animal off the market (`pending`) |
| **Notices** | The reference's six adoption kinds, word for word, written **inside** each move's transaction (N1) |
| **No schema change** | The tables were in the master from the start. `PaymentEntity` and its repository gained `adoptionApplicationId` |

### R7 — how "an explicit staff override" was read

REQUIREMENTS R7 says completion is refused while an open boarding booking
exists, "with an explicit staff override". The build does what the reference
does: **the shelter is the one who overrides**, explicitly, after being shown
what is in the way — and the refusal covers any live booking *or* vet
appointment, not only boarding. A support-staff-only override would block most
real adoptions, because a fostered animal in this data model *is* a pet under a
long boarding booking. **Confirm or change** — see §4.

### Differences from the reference

| | |
|---|---|
| **Wire shapes nest** | `{ listing, pet, shelterName, distanceMiles }`, `{ profile, user, availableCount, distanceMiles }`, `{ application, applicant, paymentStatus }` — the shape vets and caretakers already have. The flat reference types were removed from `types/index.ts`; the nested ones live in `api/adoptions.ts` and `api/shelters.ts` |
| **Every list is a cursor page** (§2.5) | The directory is `{ items, nextCursor, total }` (was offset paging) and the screens use "Show more"; shelter search and both application lists are cursor pages too (the reference returned bare arrays) |
| **The radius filters in SQL** | So `total` counts what the filters describe. The reference filtered after fetching a page, which shrank pages and over-counted. The directory stays longest-waiting first with a location too — the reference re-sorted *each page* by distance, which is no order at all across pages |
| **Draft listings are the shelter's** | `GET /adoptions/listings/{id}` serves a draft only to its own shelter, and a draft cannot be applied for. The reference served any listing by id |
| **Approving needs an available listing** | The reference set `pending` unconditionally, even over a withdrawn listing. Here approval moves `available → pending` conditionally and is a 409 otherwise |
| **Notices commit with the move** | The reference notified after its commit (N1). The application notices link to `/adoptions/{id}`; the reference's `/adoptions/applications/{id}` had no page behind it (N9) |
| **Race guards** | Applying locks the listing row, so one person cannot open two applications at once; listing an animal twice at once loses to the unique index with the same 409 |
| **`GET /users/{id}/shelter-profile` is a 404 when there is none** | Was `200 null`. Matches `/users/{id}/vet-profile`; the client reads both with `getJsonOrNull` |
| **Creating a listing** | `city`/`state`/`lat`/`lng` are optional and default to the shelter's address. The reference's schema required them while its service defaulted them |
| **Shelter search** | Active accounts only, as vets and caretakers. Sorted by available count, then response rate, then id |
| **The dashboard** | Recognises the live-engagement refusal by its `code`, not by matching words in the message |
| **The fee on a real card** | The reference's button assumed the demo provider. With Stripe configured, `/adoptions/:id` shows the checkout card form for the returned client secret |
| **Near** | The city picker of the vet and caretaker searches, filters in the URL |

### Kept as the reference has them — for you to decide

Each would change what a screen does, so none was touched (the brief allows
only §12 fixes). All are in §4.

1. **No screen creates or publishes a listing**, or reverses an adoption. The
   API does both (tested); the reference had no UI for either. A shelter's
   animals reach the directory only through the seed or the API.
2. **The applicant cannot see that their fee is paid.** The application has no
   payment field for the applicant, so the "Pay" panel stays after paying, and a
   second press says "already paid". The shelter's queue does show "Fee paid".
3. **"Approve" shows on a new application**, where only "Start review" is legal;
   pressing it is a 409. And "Decline" is hidden once approved, so a shelter
   cannot let an approved applicant go from the dashboard (the API allows it,
   with the refund).
4. **"Not yet listed"** on the shelter dashboard lists an animal whose listing is
   pending, because the directory search it reads returns available animals only.

---

## 3-H. Release hardening (2026-10-17)

| | |
|---|---|
| **CI** | `.github/workflows/ci.yml` — two jobs. *Schema + API*: a PostgreSQL 18 service, PGDG's 18 client tools, `bash db/verify.sh`, `dotnet list … --vulnerable` as a gate, `dotnet test`. *SPA*: `npm ci`, `npm run build`, `oxlint --deny-warnings`, `npm audit --audit-level=high`. Each command was run locally and passes; the workflow has not yet run on GitHub |
| **verify.sh in CI** | By committing `db/petapp_at_last_release.sql` (un-ignored). A delta-skipping mode was the alternative and would have checked nothing |
| **Vulnerabilities** | None in either package manager. Respawn 6.2.1 → 7.0.0 removed SqlClient and with it Azure.Identity 1.3.0; one dev-only npm finding fixed |
| **Endpoint suites** | `VetEndpointTests` (24) and `StoreEndpointTests` (25) — 889 tests |
| **Bundle** | Route-level splitting; entry 404 kB / 120 kB gzipped, from 847 kB in one chunk |
| **Deploy** | `deploy/publish-iis.ps1` rewritten for the two sites; it keeps the server's `config.js` and `appsettings.Production.json`. `-StageOnly` verified here. `deploy/README.md` §3–§5: publishing, payments settings, multiple instances |

**Not done: the redeploy.** Writing to `C:\inetpub\wwwroot\leash` and
`\leashfrontend` needs an elevated shell, which this session did not have. The
build is staged and verified; run `.\deploy\publish-iis.ps1` from an elevated
PowerShell. `leash_review` already has every change script (001–005).

---

## 3-M9. M9 — the admin console (2026-10-17)

REQUIREMENTS §10.2: fourteen endpoints under `/api/v1/admin`, the reference's
`AdminShell` and its eight screens, the audit log, and `tests/admin.test.ts`
ported (108 tests across `AdminServiceTests` and `AdminEndpointTests`).
`users.test.ts` was already covered by `UserEndpointTests`. One schema change:
`db/changes/005` (`admin_audit_log.seq`).

| | |
|---|---|
| **D1 — every call re-checks the role** | In the **service**, not the controller: each `IAdmin*Service` method starts with `StaffGate.RequireAsync(caller, role)`. The controller has `[Authorize]` (signed in) and decides nothing, so a route added later cannot forget a check that isn't there. Users/professionals: `support`; staff roles and deletion: `admin`; payments/subscriptions: `finance`; audit/settings: `admin`; overview: **any** staff role |
| **D2 — 403 that explains** | "This needs the "finance" staff role, which your account does not have." Never a 404 |
| **D3 — audit** | `IAuditLog.RecordAsync` is the only writer, and every mutation passes its own transaction, so the entry commits **with** the action (the reference wrote it best-effort afterwards). Actor, target, summary, metadata, IP (`X-Forwarded-For` first, else the connection — recorded, never trusted). Listed newest first, keyset on `(createdAt, seq)` |
| **D4 — not your own** | Nobody edits their own staff roles, suspends themselves or deletes themselves (403) |
| **The last admin** | Demoting, suspending or deleting an admin runs under a row lock on the active admins, re-reading the caller's own authority under it. Two admins demoting each other at once: one succeeds, the other is refused — tested. The reference counted without a lock, and its "last admin" refusal was only reachable through an actor its route would have refused anyway |
| **D5 — sessions** | Suspend and force sign-out bump `sessionsValidFrom` **and** revoke every refresh token in the same transaction. Journey 7 over HTTP: the suspended user's next request is a 401 |
| **Soft delete** | The row stays; name, email (a unique `deleted+{id}@removed.invalid`), phone, avatar, password hash, Google id, address, roles, staff roles and the Stripe customer id are scrubbed; sessions revoked |
| **V11** | Staff — and only staff — set a caretaker's background check or a vet's or shelter's verification. Verifying notifies the professional with a new kind, `profile_verified` (the reference reused `membership_started`) |
| **Finance** | The ledger with captured/refunded totals over the filter, refunds through `IPaymentLedger` (partial or full; a provider timeout is "queued", not "failed"); memberships with active count and MRR; cancel at period end or now (now: the provider is told to end it, not merely to stop renewing — the reference only set cancel-at-period-end at Stripe while marking the row ended), **resume** (spec; the reference had none), extend grace |
| **Settings** | `signupsOpen`, `maintenanceBanner`, `demoLoginVisible`, `freeShippingThresholdCents`. Only keys that actually change are stored and audited |
| **Throttle** | 120 admin writes an hour per member of staff, as the reference |
| **Lists** | Keyset everywhere with `total`; the screens keep "Previous · n / N · Next" through `useCursorPager` |

### Found on the way: an M1 session bug

**Signing back in straight after a forced sign-out was refused.** ASP.NET
serialises a cookie's `IssuedUtc` to whole seconds (RFC 1123) and a JWT's `iat`
is whole seconds, while `sessionsValidFrom` is written to the millisecond — so
a session issued in the same second as a revocation read as older than it. The
same hit "reset password, then sign in" inside one second. Both credentials now
carry the exact issue time as an `iat_ms` claim (`AuthClaims.IssuedAt`), and
the validator reads that, falling back to the coarse value for credentials
minted before the change.

**Walked** (headless Chrome, `petapp_dev`): Tom (support + finance) saw
Overview / Users / Professionals / Payments / Memberships; suspended Daniel with
a reason → Daniel's open session went from 200 to 401 → reactivated; verified a
professional; refunded $5.00 of Maya's o1 → her order read `partially_refunded`;
was shown "Staff only" on the audit page. Priya (admin) read the audit log
(every action above, with actor) and set a maintenance banner that Maya then
saw on the home page. Rosa (ops) saw Overview and Fulfilment only. Maya saw
"Staff only". No console errors; the only failed calls were those expected 403s.

---

## 3-M7. M7 — payments and membership (2026-10-17)

REQUIREMENTS §9, end to end, with the four reference suites ported **before**
the implementation (148 tests across six suites, §2). Seven endpoints, the
ledger, two providers behind each of two seams, the webhook, and three
screens: `/plus`, `/account/membership`, and checkout's Pay step. No schema
change — the M0 schema already had every table and column.

| | |
|---|---|
| **M1, M2 — the provider** | `Payments:Provider` = `demo` (default) or `stripe`, chosen once in `Payments/PaymentsSetup.cs`. `stripe` without `Payments:Stripe:SecretKey` throws at startup; an unknown value throws. Stripe goes through Stripe.net 53 (`Payments/StripeProviders.cs`); its failures become `PaymentProviderException`, **definitive** (a 4xx Stripe refused) or **transient** (timeouts, 5xx, 429) |
| **M3 — one reconciler** | `IPaymentLedger.ApplyIntentStateAsync` is the only writer of a payment's status from provider state. Its three callers: the webhook, the order page's sync, and the demo provider settling inline at checkout. Then `OrderLifecycle.SettleAsync`, which now acts only on what the ledger already says |
| **M4, M9 — the ledger** | The reference's transition table (`Payments/PaymentTransitions.cs`) is enforced on every write. Out-of-order events are refused by `lastEventAt` (event time, not arrival); a different amount than recorded marks the payment failed, not paid. The order's `paymentStatus` is mirrored in the same transaction |
| **M5 — the client secret** | Returned by `POST /orders` (and the 502 retry that creates the intent) only; never a column, stripped from webhook payloads before use, never returned by sync |
| **M6, M7 — the webhook** | `POST /webhooks/stripe`: 403 for everything while `Payments:Stripe:WebhookSecret` is unset; the raw body verified by Stripe.net (5-minute tolerance, API version not enforced); then the claim protocol — new / duplicate / in-flight / retry after a dead worker (5-minute lease) / exhausted after 5. A business "no" is a 200 skip; a thrown error is a 500 so Stripe redelivers. **Delivered twice → processed once**, shown over HTTP in the test suite and against the running API |
| **M8 — refunds** | Full or partial, recorded with who issued them. The row is written `pending` under a lock on the payment **before** the provider is called. A transient failure leaves it pending and the hourly housekeeping re-sends it under the same idempotency key; a definitive one marks it failed. A refund confirmed but not yet folded into the totals still blocks a second (found by the ported suite — see below). Refunds issued from Stripe's dashboard flow back in through `charge.refunded` |
| **Disputes** | `charge.dispute.created` → `disputed`; closed won → `paid`, lost → refunded in full |
| **M10–M12 — membership** | Stripe's own status vocabulary. `ISubscriptionReconciler.ApplyAsync` is the only writer of `subscriptions`, last-writer-wins by event time; `past_due` opens a 7-day grace window during which benefits continue. Membership notices (`membership_started`, `_payment_failed`, `_cancelled`, `_ended`) go out in the reconciler's transaction |
| **M11 — entitlements at the point of use** | `IEntitlementService` reads the database in the request: free shipping in `OrderService.PriceAsync` (quote and checkout, recorded in `benefitsApplied`), the 20% consult discount snapshotted in `AppointmentService.CreateAsync`, the 2-hour lead time in both `BookingService` and `AppointmentService`. A too-soon request's 409 carries `earliestAt`, `memberEarliestAt` and `isMember` |
| **M13–M15 — membership operations** | Checkout, cancel at period end, resume, portal, sync. M14: a plan the provider cannot sell is `purchasable: false` and checkout is a 503. M15: the provider customer id is stored on the user and reused |
| **Late payment on a dead order** | New. If a payment settles after its order was cancelled (the hold expired during a card challenge), it is refunded rather than left against an order whose stock was released. Leaving an unpaid order also cancels its intent at an asynchronous provider |
| **Throttles** | Membership checkout 10/hour; membership and order sync 60/hour, per user — as the reference had them |

### The demo provider sells Leash Plus — the deliberate departure

The reference had no demo subscription provider: without Stripe, membership
checkout was always a 503, so nothing about Leash Plus could be seen working
without keys. Here `DemoSubscriptionProvider` sells it: a one-month subscription,
settled inline **through `ISubscriptionReconciler`** plus an invoice row in the
ledger — the same two writes `customer.subscription.created` and `invoice.paid`
make. No money moves, exactly as with the demo store provider. It has no billing
portal (503) and no renewal loop: the period simply runs out.

### One bug the ported suite found

**Two refunds at once could both succeed.** Between the provider confirming a
refund and the ledger folding it into the payment's totals, the refund row says
`succeeded` while the payment still says `paid` with nothing refunded — and the
"already refunding?" check looked only for `pending`. A second refund in that
window passed every check. The in-flight check now counts a succeeded refund
whose `settledAt` is still empty. The reference had the same window.

### The seeded memberships are now relative to seeding time

The dev seed dated the three subscriptions absolutely; the active one lapsed on
2026-10-16, which would have made every "member" fixture a non-member. D001 now
dates them from `now()`, as the reference's seeder did. `petapp_dev` was rebased
the same way.

**Walked** (headless Chrome, `petapp_dev`, API on :5001 with a local webhook
secret): Maya's quote charged $5.99 shipping → `/plus` → "Join Leash Plus" →
landed on `/account/membership` showing Leash Plus, Active, renews in a month,
20% → the quote and cart then showed free shipping, "saving you $5.99" → a vet
appointment recorded **$68 against the clinic's $85** → a caretaker booking 3
hours out was accepted (members' lead time) → "Cancel booking" showed the C14
warning; dismissing kept it, confirming cancelled it → cancel and resume the
membership → the bell read "Your membership will end", "Welcome to Leash Plus".
A signed `invoice.paid` posted twice: `200 {effect}` then `200 {claim:
duplicate}`, one ledger row, `processed, attempts 1`; unsigned and wrong-secret
posts were 400. No console errors, no failed API calls.

**Not walkable:** the Stripe path itself — no keys on this machine. The
`StripePaymentProvider`/`StripeSubscriptionProvider` request shapes follow the
reference and Stripe.net's typed options, but have never been sent to Stripe.
The signature check and every webhook branch are covered by the ported suites.

---

## 3-M8. M8 — notifications (2026-10-17)

REQUIREMENTS §10.1, end to end: `GET`/`POST /notifications`, the
reference's `NotificationBell` mounted in both header bars, the email half
through an outbox, and `tests/notifications.test.ts` ported (45 tests across
`NotificationServiceTests`, `NotificationEndpointTests` and the fulfilment
case in `OrderServiceTests`). The support page's promise of shipping
notifications is now true.

| | |
|---|---|
| **N1 — one gate** | `INotifier.NotifyAsync`. Handed to `BookingService`, `AppointmentService` and `OrderLifecycle` and to **no controller** — the same split as `IOrderLifecycle`/`IOrderService`. Controllers get `INotificationService` (list, mark read) |
| **Inside the move's transaction** | Each status machine passes its own scope, so the notice commits if and only if the move does. A refused move (an owner accepting their own booking) leaves no bell and owes no email. The reference notified after commit; a crash between the two lost the notice. A ghost recipient is zero rows (`INSERT … WHERE EXISTS`), not an error that would abort the caller's transaction |
| **What is announced** | The reference's three tables word for word, in `Services/Notices.cs`: booking accepted/declined; appointment confirmed/declined/completed; order shipped/out for delivery/delivered — to the owner/customer, never to whoever moved it. Cancellations, picking, packing and "in progress" stay silent |
| **One place per service** | `BookingService.UpdateStatusAsync`; `AppointmentService.AnnounceAsync`, which both the status path and the visit-summary path end in (the summary is the only way to `completed`); `OrderLifecycle.MoveAsync`, which the ops console, the fulfilment job and settlement all go through |
| **N9 — href** | `/booking/{id}`, `/appointments/{id}`, `/store/orders/{id}` — the SPA's own routes |
| **N6 — the outbox** | `db/changes/004`. One `notification_outbox` row per enabled out-of-band channel, written with the notification. `NotificationOutboxWorker` drains it every 15 s: claim with `FOR UPDATE SKIP LOCKED` under a 5-minute lease, deliver, record conditionally on the lease. Failures back off 1 m → 5 m → 30 m → 2 h → 6 h, then `failed` with `lastError`. Suspended/deleted recipients are `skipped`. At-least-once; the outbox id goes to Resend as `Idempotency-Key` so a retried send lands once. **Safe on every instance**, unlike the fulfilment job |
| **N3 — channels** | `INotificationChannel` (`Notifications/NotificationChannels.cs`). In-app is the row itself; `EmailChannel` via `IMailer`; `PushChannel` registered and **disabled** — no outbox rows are written for it, and delivering one would throw rather than report a push that never happened |
| **N5 — escaping** | `NotificationEmail.Render` HTML-encodes every interpolated value: first name, title, body (which quotes the owner's `appointment.reason`), and the link. Pinned with a `<a href="https://evil…">` reason and a `<b>` name. The plain-text part is text and is not escaped |
| **N7 — read only what was seen** | `POST /notifications { ids }` marks exactly those of the caller's ids that are unread; `{}`, `{ids: []}` and the reference's `{id}` are a 400, never "everything". The bell sends the unread ids it rendered. Somebody else's id matches nothing |
| **Ordering** | `notifications.seq` (identity) breaks `createdAt` ties — a catch-up fulfilment run writes three notices in one millisecond, and ids are random (ARCHITECTURE §9.11). The list is keyset-paged on `(createdAt, seq)` with `nextCursor`, 30 a page, like every other list |

**Walked** (headless Chrome, `petapp_dev`): Liam accepted b1 from the booking
page → Maya's bell read "1 unread" → opening it showed "Your booking was
accepted" and cleared the count → clicking it landed on `/booking/b1`. Maya
bought dental chews; Rosa (ops) walked the order from "Start picking" to "Mark
delivered" in the console → Maya's bell read "3 unread", newest first
(delivered, out for delivery, on its way). The API log shows the outbox
sending all four emails. Phone width: one bell, in the mobile bar. No console
errors, no failed API calls.

**Contract departures** — `GET /notifications` adds `nextCursor`; `POST` takes
`{ ids: string[] }` (required, 1–100) instead of `{ id? }`. `web/src/api/notifications.ts`
matches. The bell itself is the reference's file with §6 applied and the N7
change in `openPanel`.

**Not done, deliberately:** the bell fetches once per sign-in, as the
reference did — a notification that arrives while the app is open shows after
a reload (the header does not remount on navigation). No polling was added
(no API change to make a screen fit).

---

## 3-0. The UI parity pass — what landed

Every screen M1–M6 built is now a port of the reference screen rather than a
fresh design: 34 reference components added to `web/` (`components/dashboard/*`,
the `ui/` kit — `Panel`, `ProfileHero`, `ResultsGrid`, `SelectFilter`,
`ToggleChips` — `PetCard`, `ReviewCard`, the three status badges,
`AvailabilityCalendar`, `AuthRequired`, `search/`, `booking/`, `reviews/`, eight
`vet/` components, five `store/` components, `DevAccountSwitcher`) and every page
rewritten from its `app/**/page.tsx`. **No API change in the pass itself; its follow-up (the owner's three decisions, §4) added a column and opened one endpoint — 539 tests.**
Walked headlessly as owner, caretaker, vet and signed out: no console errors and
no failed API calls beyond the expected signed-out `401 /me`.

### Differences from the reference that remain — all deliberate

| Screen | Difference | Why |
|---|---|---|
| Hero, caretaker and vet search | Location is a city picker; no "end date" box | The reference's free-text location and end date filtered nothing (rule 3) |
| Search, vets, store, orders | "Show more" instead of page numbers or full lists; counts read "12+" | Every list is a cursor page and the API never counts the set |
| Search, vets, store | Filters live in the URL | So `/pet-health` → `/vets?emergencyOnly=true` and "Shop everything for Bruno" land correctly |
| Appointment | No "Complete visit" button; the visit-summary form completes the visit | STATUS §5 |
| Visit summary form | Offers `allergy` | V9 |
| Product page | Rx gate and allergen warning come from `POST /orders/quote` for that pet and quantity | P8/S18 — the reference duplicated both rules in the browser. A side effect: a quantity beyond the refills is refused there too |
| Store grid | No per-card allergen flag | Only a client matcher could produce it (S18). The product page and cart show the server's finding |
| Cart | The quote's allergen warning under each line | Rule 3 |
| Booking and appointment detail | Either party can cancel through `in_progress` | §11.1/§11.2 as settled; the reference stopped earlier and contradicted its own support page |
| Booking thread | Explicit mark-as-read after the thread renders | C10 |
| Pet page | Non-owners see only the health record; the owner has "Remove {name}" under the form | The reference showed vets an edit form the server refuses; delete is the only UI for the 409 rule |
| Checkout | The Pay step (`PaymentForm`) appears when `config.js` has a Stripe publishable key; a 502 after the order exists turns the button into "Retry payment" | The key is runtime config (`config.js`), not a build-time env var, so a deployed site can be switched without a rebuild. "Retry payment" is the API's documented failure mode (S17) |
| Ops queue | No refund button | As in the reference — refunds are the M9 admin console |
| Vet profile | The emergency panel's number is the clinic's own line (`clinic.phone`), not the vet's personal phone; the vet's profile form has a "Clinic phone" field the reference lacked | Owner's decision (§4) — the reference leaked the whole user record |
| Caretaker and vet profiles | Signed out, review bylines show the author's name | `GET /users?ids=` is now public (§4); in the reference it needed a session too |
| Pet page | The owner's "Remove" link stays | Owner's decision, 2026-10-10 |
| Notification bell | Opening the panel marks read **only the unread items it shows** (`POST /notifications { ids }`), not everything | REQUIREMENTS N7 — the reference cleared notifications that arrived after the panel was fetched, and every one beyond the thirty it showed |
| Shelter dashboard | A placeholder | M10 |
| Admin lists | "Previous · 2 / 5 · Next" kept, over cursor pages (`useCursorPager`) | §2.5; the reference paged by offset. The total still drives the page count |
| Admin overview | No "Support assistant" panel; visible to **any** staff role | The assistant is out of scope (§14); the spec says any staff, the reference gated it on `support` so ops-only staff had no landing tab |
| Admin memberships | A "Resume" button on a membership set to end | REQUIREMENTS §10.2 lists resume; the reference had cancel and extend-grace only |
| `/plus`, `/account/membership` | Joining works on the demo provider: the membership starts at once and the page lands on `/account/membership?checkout=success` | The reference had no demo subscription provider and answered 503, so Leash Plus could not be seen working without Stripe keys. The demo settles through the same reconciler as the webhook (M3). M14's 503 is kept for Stripe without a price |
| `/account/membership` | "Manage billing" on the demo provider is a 503 toast | There is no billing portal to open; not pretended |
| Booking and appointment detail | "Cancel" inside the last 12 hours asks to confirm | C14, owner's decisions 2026-10-10 (bookings) and 2026-10-17 (appointments too). UI only; the server rule is unchanged |
| Booking and appointment requests | A too-soon request's 409 carries `earliestAt`, `memberEarliestAt`, `isMember` | As the reference's appointments route did; now on bookings as well. The screens still show only the message |

### Fixed on the way

- **Product images were broken throughout the store** since M6: the reference
  serves them from `public/products/`, which was never copied. Now in
  `web/public/products/` (25 SVGs).
- **The page never scrolled to the top on navigation**, and `#hash` links did
  nothing. `ScrollRestoration` in the shell.
- **The selected segment of `SegmentedControl` was invisible** (white on white):
  a `-z-10` pill inside a non-stacking button. Also in the reference. `isolate`
  on the container — this fixes the "Viewing as" toggle too.

---

## 3. M6 — what landed, and what M7 inherits

The store end to end: catalogue search, the server-side quote, checkout with
reserved stock, order history, the status machine, a customer cancellation
window, an ops console, and a background job that walks paid orders to the
door. Ten endpoints, seven screens, 116 tests.

Journey 4 of REQUIREMENTS §13 — *a prescription unlocks an Rx-only product →
cart → quote → pay → track to delivered* — is walkable now, with the demo
payment provider standing in for M7's. That is the seam `BUILD_PLAN.md` says
justifies the architecture: the prescription a vet writes in M5's visit summary
is what `ListAuthorizedProductSlugsAsync` reads at the quote.

### The rules M6 settled

| | |
|---|---|
| **S9 — the one High-severity defect** | The reference's `POST /orders` never checked that the named pet was the caller's, while `quote` did. So a stranger's `petId` bought that animal's Rx diet, and the 201-vs-409 difference read its prescriptions. **Closed inside `OrderService`**, on both quote and create, before the pet is used for anything — a future route that forgets cannot reopen it. Pinned by four tests, including "the refusal is identical whatever the pet holds" |
| **The client's prices are display-only** (S3, S10) | No request type has a price field. Quote and create both re-read the catalogue. Verified over HTTP: a body claiming `unitPriceCents: 1, totalCents: 1` was charged 2005 |
| **Oversell** (S12) | One statement: `UPDATE … SET stock = stock - q WHERE stock >= q`. PostgreSQL re-evaluates the `WHERE` after the row lock, so two racing checkouts cannot both take the last unit. Concurrency test run eight times, stable |
| **The order exists before money moves** | `[tx: reclaim → re-quote → take stock → order @ pending_payment] → intent → ledger row → settle`. A failure after the commit leaves an unpaid order holding stock — retryable, nothing to compensate. The reference had the inverse once and lost charges in the gap |
| **Abandoned holds are reclaimable, not reclaimed** | 15-minute hold. Checkout reclaims expired holds on the products it is buying, in its own transaction; the job sweeps the rest. One `UPDATE … RETURNING` claims an order, so a race between the two returns stock exactly once (tested) |
| **Restock only if it never shipped** | `delivered → refunded` is legal. Refunding a delivered order returns money, not inventory — unless staff pass `Restock` for goods that physically came back |
| **Cancelling a paid order refunds it** | The reference's original bug left `paymentStatus: paid` on a cancelled order |
| **Moves are conditional on the status read** | Three writers — ops, the job, settlement. `WHERE status = @from` means a concurrent move loses cleanly instead of both applying |
| **Ops moves check authority first** | Unlike bookings and appointments, where legality comes first. A customer is not a party to the order's fulfilment and learns nothing about its state from that route |
| **`refillsLeft` is spent at checkout** (P9) | The owner's 2026-09-22 decision, now implemented. Inside the order's transaction, after the stock, the pet's active prescriptions are locked `FOR UPDATE`, re-counted, and decremented conditionally. **One refill per unit**, unlimited (`null`) cover used first, then soonest-to-expire. A quote refuses a quantity the refills cannot cover. `Services/PrescriptionCover.cs` is the whole rule; eight tests, including two checkouts racing for the last refills |
| **Allergen warnings, one matcher** (S8, S18) | Computed in the quote by `CatalogService.MatchingAllergens` — the same matcher as the recommendations shelf. The reference had three. A warning, not a refusal |
| **An order that is not yours** | 404, as everywhere. Ops (and admin) can read any order |

### The two-service split, and why

`IOrderService` is what controllers get, and **every method on it authorizes**.
`IOrderLifecycle` is the bare state machine — no caller, no authorization — and
**no controller is ever handed it**. The fulfilment job and payment settlement
need to move an order without pretending to be somebody; giving them a
caller-less method on the same service a controller holds would have been one
injected dependency away from an unauthenticated status endpoint. Same
principle as a repository: the thing that writes does not decide who may.

### Two real bugs found by the ported suite

1. **A catch-up fulfilment run scrambled the customer's timeline.** Four stages
   in one run share one timestamp; the only remaining tie-break was the event
   id, a random UUID. A customer read *shipped, delivered, out for delivery*.
   The reference never hit it because its cuids were time-ordered. Fixed by
   ordering on lifecycle position as the tie-break — correct rather than merely
   plausible, because an order's statuses only move forward and each appears
   once. Checkout could hit it too: placed and paid can land in one millisecond.
2. **My own concurrency test asserted the wrong invariant** — that the second
   of two identical moves fails. It may instead read the already-moved status
   and take the documented no-op. What must hold is "applied exactly once", and
   that is what is tested now, alongside a genuine two-destination race.

### Departures from the reference contract

| | |
|---|---|
| **`ProductPage` is `{ items, nextCursor }`** | Was `{ items, total, limit, offset }`. Keyset like every other list. `types/index.ts` updated; nothing used the old shape |
| **`CartQuote` gained `allergenWarnings` and `amountToFreeShippingCents`** | The first because S18 wants one matcher and it must be the server's; the second because the threshold lives in settings, which the client cannot see |
| **`POST /orders` responds `{ ...order, payment }`** | Matches `PlacedOrder extends Order` in the web contract |
| **Duplicate product ids in one basket are a 400** | Two lines for one product each pass the stock check alone and could together oversell it |

### What is deliberately waiting for M7 and M8

- **The payment provider is the demo one.** `IPaymentProvider` is the seam —
  `CreateIntentAsync` / `GetIntentAsync` / `RefundAsync`, `Asynchronous` — and
  M7 registers Stripe in its place. The order code already creates the order
  before the intent, which is the ordering a real card needs.
- **Refunds are not yet retryable.** The refund runs after the status commits,
  because it is a third-party call. The demo cannot fail; Stripe can, and M7's
  ledger must write a pending refund row *before* calling the provider. Until
  then a failed real refund would leave a `cancelled` order with `paid` money.
- **Nobody is a member.** The quote hard-codes `freeShipping = false`; `discountPct`
  on appointments is 0; lead time is the standard 24 h. Three call sites, all
  marked, all the safe direction.
- **Notifications** for shipped / out for delivery / delivered are M8's.
  `OrderLifecycle.MoveAsync` is the one place to raise them.
- **The second half of `tests/orders.test.ts`** (lines 434–868: intents,
  webhook idempotency, refund accounting, the payment state machine). Port it
  *before* writing M7, as `BUILD_PLAN.md` says.

### The landing page

Ported from `app/page.tsx` with one change worth knowing. The reference's
search bar collected a free-text location and a `service`; no endpoint read
either — the location filtered nothing and `service` was the wrong key. The
hero now offers a **city picker** mapped to coordinates (`lib/cities.ts`), so
the distance search M4 built in SQL is reachable from the UI for the first time,
and it emits `serviceType` and `startDate`, which the search page now honours.
The caretaker card is shared between the search grid and the landing strip
(`components/CaretakerCard.tsx`).

---

## 3a. M5 — vets and appointments (reference)

Vets and appointments, end to end: 12 endpoints, six screens, and
`appointments` and `vets` ported from the reference suite (103 tests). The
scaffolding M2–M4 left was grown rather than duplicated — `IAppointmentRepository`
went from one read method to seven, `AppointmentTimelineDto` now serves both the
pet timeline and the appointment resource, and `IReputationService` grew its vet
arm beside the caretaker one.

`IsAppointmentParticipantAsync` has been waiting since M2 with no caller. It has
one now.

### The rules M5 settled

| | |
|---|---|
| **The status machine is §11.2** | `confirmed`, not `accepted`. Its own `AppointmentStatuses` type rather than a shared one with bookings, so a copy-pasted `"accepted"` fails to compile rather than failing at the transition table. Pinned by a test |
| **Legality vs authority** | Unchanged from M4 and checked in the same order. Illegal move → **409**; legal move by the wrong party → **403**. An owner cannot confirm their own appointment (V6) |
| **Who drives what** | `confirmed`/`declined`/`in_progress` → vet only. `cancelled` → either. `completed` is not a button at all — see below |
| **The fee** | Computed server-side from the clinic's `consultFee`. **Three numbers are recorded**, not one: `baseFeeCents`, `discountPct`, `feeCents` (V4). A membership that lapses next month must not rewrite what somebody was told last week. All integer cents, rounded once |
| **The pet** | Checked against the caller, which the reference never did. An appointment is *how* a vet earns `CanAccessPetRecords`, so an unchecked `petId` would hand any animal's clinical file — and the right to write prescriptions against it — to any clinic named in a request |
| **A vet review is one-directional** | The owner reviews the vet. A clinician who tries gets a 403 named `OneDirectionOnly`, not a missing feature. This is what `ReviewKinds` is for |
| **`verificationStatus` is staff's** | V11. Absent from `VetPatchRequest` and absent from the `UPDATE` statement — a licence badge its holder can grant themselves tells an owner nothing |
| **An appointment that is not yours** | 404, not 403. Same reasoning as bookings |

### Completing a visit is not a status change

`POST /appointments/{id}/visit-summary` is what moves an appointment to
`completed`, and there is no button that does it without a summary. That is
deliberate: a consultation that could be marked done with no clinical record of
having happened is a gap in the patient's history that nothing would ever
notice.

**This is the seam `BUILD_PLAN.md` calls the thing that justifies the whole
architecture**, so it is worth stating exactly what it does:

- the access decision, every record and the status move commit in **one
  transaction**;
- each record is stamped with the vet profile id `CanAccessPetRecordsAsync`
  **returned when it granted access** — never one looked up separately, never
  one from the request body;
- each record's `petId` comes from the appointment row and its `appointmentId`
  is the route's. **Any `appointmentId` in the body is overwritten**, which is
  what makes REQUIREMENTS V8 structurally impossible here rather than merely
  checked. There is no combination of inputs that files a finding under another
  animal's visit.

`MedicalRecordService.CreateAsync` reaches the same guarantee the other way, by
checking: a cited `appointmentId` must be for this pet, and must be the author's
own — the vet's clinic for a vet, the booker for an owner. That closes V8 on the
ordinary record route too, which is the one the reference got wrong.

### Two defects from §12 closed on the way

1. **V9 — the visit-summary form omitted `allergy`.** It now offers every type
   the server accepts, generated from `RECORD_TYPE_OPTIONS` rather than typed
   out, so a seventh type would appear without anyone remembering. A vet who
   found a food allergy during a consultation previously had nowhere to record
   it, and the allergy list is exactly what the store's recommendations read.
2. **Review lookups filtered on `bookingId` without `kind`.**
   `ListForSubjectAsync` and `FindByAuthorAsync` both take `kind` now, and it is
   required rather than optional. Booking ids and appointment ids happen to come
   from disjoint prefixes today, which is the kind of accident that stops being
   true when somebody changes an id scheme.

### Three pieces of refactoring, deliberately small

- **`Persistence/Cursor.cs`** — the keyset cursor encode/decode that
  `BookingRepository` and `CaretakerRepository` each had a private copy of.
  Appointments would have been a third. All three now share it.
- **`Services/LeadTime.cs`** — C13's 24/2 hours, which a booking and an
  appointment both enforce. **This replaces `BookingService.LeadTimeHoursFor` as
  the one place M7 wires entitlements**; STATUS §4 is updated to match.
- **`VetAppointmentEntity` moved out of `ProductEntity.cs`** and
  `AppointmentTimelineDto` out of `CatalogDtos.cs`, into `VetEntities.cs` and
  `VetDtos.cs`. Both were parked there by M3 because vet care had no file yet.

### Where the checkpoint picks up

**M5 is done; days 19–20 are not a formality.** Journey 3 of REQUIREMENTS §13 —
*book a vet → vet completes a visit summary → a prescription appears in the
pet's record* — is now walkable end to end, and is asserted at the service level
by `AppointmentServiceTests`. Journeys 1–3 are the checkpoint's pass criteria.

Nothing has ever been deployed and there is no CI. See §4 for the specific
things found while building M5 that will make the first deploy harder.

---

## 3b. M4 — caretakers and bookings (reference)

Caretakers and bookings, end to end: 13 endpoints, six screens, and
`bookings`, `caretakers`, `messages`, `reviews` and `reputation` ported from the
reference suite.

`IsBookingParticipantAsync` has been waiting since M2 and now has its callers —
every booking read, every status move, every message and every review goes
through it.

### The rules M4 settled

| | |
|---|---|
| **Legality vs authority** | Two separate tables. An illegal move is **409** (a rule about the booking); a legal move by the wrong party is **403** (a rule about the person). Legality is checked first — more useful to say, and it does not leak the status to someone probing with the wrong verb |
| **Who drives what** | `accepted`/`declined`/`in_progress`/`completed` → caretaker only. `cancelled` → either. **An owner cannot accept their own booking** (C8) |
| **The price** | Computed server-side from the caretaker's rate card. The request has no price field, so there is nothing to tamper with. All integer cents — hours to the nearest, days rounded up, both floored at one unit |
| **The pets** | Every id on a request is checked against the caller. A booking is *how* a caretaker earns `CanViewPet`, so an unchecked `petIds` would hand any animal's file to any caretaker |
| **Reading messages** | An explicit `POST …/messages/read` (C10). The `GET` marks nothing |
| **Reputation** | `rating`, `reviewCount` and `responseRatePct` are derived, and `ReputationService` is their only writer. The patch type has no such fields, so a caretaker cannot award themselves one |
| **A booking that is not yours** | 404, not 403. Ids are sequential, so the distinction would let a caller count the marketplace's volume |

### Search runs in PostgreSQL now

REQUIREMENTS C4 and the standing rule in §5. The reference read every caretaker
with their pricing and availability and filtered the array in Node — a table
scan plus a full materialisation, and unpaginable, because the page boundary is
decided after the work is done.

`CaretakerRepository.SearchAsync` does the filtering, the haversine distance,
the price range and the ordering in one statement, and returns a page plus a
cursor. The cursor is **keyset, not offset**: it compares against the last row's
sort key, so it neither repeats nor skips when reputations move between pages.
`OFFSET 200` does both. Two tests walk the whole result set one page at a time
and assert it equals the unpaginated list, in both sort orders.

### Two requirements are deliberately part-done

1. **C13 — priority booking.** The lead-time rule is enforced: a booking needs
   24 hours' notice. The Leash Plus arm that shortens it to 2 is not wired,
   because entitlements are M7. `BookingService.LeadTimeHoursFor` is the one
   place M7 changes, and it currently answers "non-member" for everyone — which
   is the safe direction, refusing bookings a member should be allowed rather
   than allowing ones nobody should.
2. **C14 — the cancellation window. Settled: there isn't one, for now.**
   §11.1 (the normative table) lets either party cancel from any non-terminal
   state with no time bound, and that is what ships. C14's "published window"
   is **deferred to M7 by the owner's decision**, to be designed together with
   cancellation *penalties* and refunds — a cutoff with no money behind it is a
   rule with no consequence, and picking the hour before knowing the penalty
   would be guessing twice. Do not add one before then.

### Where M5 picks up

`IAppointmentRepository` still has the one read method M3 added — grow it rather
than starting a second interface. `AppointmentTimelineDto` is one record whose
`Fee` is written conditionally, replacing the reference's two TypeScript types;
extend it rather than adding a parallel DTO.

`ReputationService` is built to take the vet arm: the answered-status list is the
only thing that differs (`confirmed` where a booking says `accepted`), and the
shelter arm in M10 needs `responseRatePct` only — shelters have no rating or
review count until `Review.kind` grows an adoption arm.

`ReviewService` already writes `kind`, and `ReviewKinds.VetAppointment` exists
and is exercised by the read tests against seeded rows. M5 adds the write path:
**one direction only** — the owner reviews the vet. A clinician rating the client
is a different and much worse product.

---

## 3c. M3 — pets and the health record (reference)

Pets and the health record, end to end: 8 endpoints, the three owner screens,
and `tests/pets.test.ts` + `tests/medical-records.test.ts` ported in full.

`IAccessService` is now called from every action that touches a pet — which is
the half of M2 that nothing could verify until this milestone existed.
`PetEndpointTests` walks each route anonymously to prove `[Authorize]` is on it,
because that gap is where an authorization hole lives.

### The rules M3 settled

| | |
|---|---|
| **Who sees a pet** | Owner, a sitter with a qualifying booking, a treating vet. A stranger gets 404, never 403 |
| **Who sees the health record** | Owner and treating vet only. **A booking is not clinical access** — the sitter's panel says so rather than rendering empty |
| **Who writes a record** | A treating vet writes any type, stamped with the vet profile the access check returned. An owner writes `allergy` and `weight` only |
| **Who deletes a record** | The author. An owner reads their animal's whole history and cannot remove what a vet wrote |
| **Who sees recommendations** | The owner only — the shelf is a readout of the animal's allergy list |
| **The fee on a visit** | Present for the booker, **absent from the JSON** for everyone else. Not null — absent |

### `refillsLeft` — REQUIREMENTS P9, decided

The spec required a decision and forbade shipping the inconsistency. **Zero
means exhausted and stops authorising products; null means the vet set no
limit and it never runs out.** That is expressed once, in
`MedicalRecordRepository.ActivePrescription`, and it is the only definition of
"is this prescription active?" in the codebase — P8 exists because the old
system had four and only the SQL one gated money.

**What this hands M4/M6:** nothing decrements it yet. **M6 must decrement
`refillsLeft` when an Rx line is bought**, in the same transaction as the stock
decrement, or the column goes back to being decorative and a single
prescription authorises unlimited purchases until it expires. That is the
inconsistency P9 named; M3 closed the read side of it and M6 owns the write
side.

> **Since done.** M6 spends refills at checkout, one per unit, in the order's
> transaction — see §3 and `Services/PrescriptionCover.cs`.

### Two things that need a human decision

1. **Deleting a pet is blocked once it has any clinical history** (409). All
   three foreign keys onto `pets` are `ON DELETE CASCADE`, so a raw delete
   takes the animal's records, its appointments and any adoption listing with
   it — an owner deleting forty records they did not author by deleting the
   patient, which is the wholesale version of what "only the author may delete
   a record" exists to prevent. **The gap: there is now no way to retire a pet
   that has died.** That wants a soft delete (`deletedAt`, filtered from lists,
   records kept hanging from it) — a schema change plus a decision about what a
   bereaved owner should still be able to see. Not guessed at here.
2. **`Species` is three values** (`dog`, `cat`, `other`), because
   `web/src/types/index.ts` says so and the same three constrain a product's
   `species` and a professional's `acceptedSpecies`. Widening it is a contract
   change: `PetEnums.cs`, `types/index.ts`, and every label map keyed on it, in
   one commit.

### Where M4 picks up

`IsBookingParticipantAsync` has been waiting since M2 and finally gets its
caller. `IAppointmentRepository` exists with one read method — M5 grows it
rather than starting a second interface. `ICatalogRepository` has products for
the recommendation query only; M6 adds search, filtering, sorting and cursor
pagination.

`AppointmentTimelineDto` is one record whose `Fee` is written conditionally,
replacing the reference's two TypeScript types. M5 should extend it rather than
add a parallel appointment DTO.

---

## 3d. M2 — the authorization core (reference)

**No endpoints. Pure predicates, used by every other module.** All nine are in
`IAccessService` / `AccessService`, backed by a dedicated `IAccessRepository`,
with `tests/access.test.ts` ported in full (`AccessServiceTests`, 35 cases).

| Predicate | Rule |
|---|---|
| `OwnsPetAsync` | The pet's `ownerId` is the caller |
| `CanViewPetAsync` | Owner, **or** a caretaker/vet with a qualifying engagement |
| `CanAccessPetRecordsAsync` | Owner, **or** a vet with a qualifying appointment. Returns `RecordAccess(Allowed, AsVetId)` |
| `IsBookingParticipantAsync` | The booking's owner, or the user behind its caretaker profile |
| `IsAppointmentParticipantAsync` | The appointment's owner, or the user behind its vet profile |
| `OwnsCaretakerProfileAsync` / `OwnsVetProfileAsync` / `OwnsShelterProfileAsync` | The profile's `userId` is the caller |
| `HasStaffRoleAsync` | `staffRoles` contains it, or `admin`. Also requires `status = 'active'` |

Three things about the shape that M3 onward depends on:

- **Every predicate takes an optional `ITransactionScope`**, like a repository
  method. It is there for the re-check on a write: a service that opens a
  transaction, verifies the caller may act and then writes must run the
  verification *inside* that transaction, or it approves a row the write can no
  longer rely on. Pinned by a test.
- **`IAccessRepository` is its own repository**, deliberately not M3–M5's. Its
  projections are one or two columns each, and nothing a feature team does to
  `IPetRepository` can widen an authorization query. Do not consolidate them.
- **A refusal is indistinguishable from an absence.** Every predicate answers
  false for a row that does not exist. Ids are sequential (`p1`, `p2`, …), so a
  caller able to tell "no such pet" from "not your pet" can enumerate the table.
  Controllers turn both into 404.

### `Pet.ownedSince` — read this twice

It is an **authorization input, not a display field**. It is what makes a
caretaker's or vet's record access *end* when a pet changes hands.

Both engagement-based predicates require the engagement granting access to have
been **created at or after `ownedSince`**.

It was chosen over matching the engagement's `ownerId` to the pet's current
`ownerId` because that version depends on a *mutable* column somebody may
reasonably backfill one day — which would silently restore every grant this
exists to end. `createdAt` is written once and never touched.

**Known limitation — carry it forward, do not regress it:** this ends access
that outlives *ownership*, not access that outlives *time*. Under a single
owner, a vet who saw a pet once years ago retains record access, which includes
writing prescriptions that unlock Rx-only products. A trailing window on
`CanAccessPetRecords` is the fix if it is ever prioritised.

**M3 owns the other half of this.** The predicates read `ownedSince`; nothing
writes it yet. Whatever M3 (or M10's adoption transfer) does to move a pet must
set `ownerId` and `ownedSince` **in the same statement**. Setting the owner
without the timestamp leaves every derived grant from the old household alive,
and no test outside this suite would notice.

### Where predicates get called

M2 added no endpoints, so nothing changed visibly. From M3 onward, every
controller action touching a pet, booking, appointment or profile calls one
first. The `OwnsPet` check on anything touching a pet is on the
**never cut** list in `BUILD_PLAN.md` §7.

Two predicates have no caller until later milestones — `OwnsShelterProfile`
waits for M10, `IsBookingParticipant` for M4. They are here rather than there
because §4 requires the set ported in full, together, and reviewed once.

---

## 4. Open items

| | Item |
|---|---|
| 🟡 | **Linux host (netcup VPS, §3-DEP)**: **deployed with demo data** at https://v2202612486280584006.luckysrv.de. Still to do: (1) the server's own hardening, done by hand: **a new root password** (the provider's was shared in a chat), named sudo accounts, key-only SSH (`deploy/README.md` step 1). A deploy key from the dev PC (`~/.ssh/leash_netcup_ed25519`) is in root's `authorized_keys`; (2) **the client's domain**, or the netcup host name meanwhile; (3) **demo or real data**: real people need §6 of the EU hosting checklist first, including the data-centre country in `docs/processors.md` row 1 (netcup's location for this VPS isn't confirmed); (4) **off-server, encrypted backups**: the nightly dumps sit on the same disk; (5) Resend (EU) and Stripe when they're wanted; (6) whether the IIS review server at `13.238.107.47` stays. `NU1903`: `Microsoft.Bcl.Cryptography` 10.0.2 has a known high-severity advisory, a transitive package; bump it |
| | ~~`origin/main_newDev` still has the pre-rewrite commit hashes.~~ **Settled 2026-09-21.** The history rewrite is on the remote: `origin/main_newDev` and local `main_newDev` are both at `9ff75e2`, and all 8 commits are authored *and* committed by `rehman427 <abdulrehmanlatif65@gmail.com>` with no Claude trailers. No force push is outstanding. The pre-rewrite history is kept at `backup/main_newDev-pre-rewrite` (`90a6473`, old authorship + trailers) and `backup/main_newDev-pre-name-rewrite` (`e59b561`) — **local refs only, never pushed.** Delete them when you no longer want the old hashes recoverable |
| ⚠ | A cookie copied before sign-out keeps working — deliberate, pinned by a test, documented in `BUILD_PLAN.md` §11. **Do not "fix" it by bumping the watermark on logout** |
| | `tests/` in the reference project has 28 Vitest suites. 21 are ported in full (M8 added `notifications`; M7 `webhooks`, `stripe-signature`, `entitlements` and the second half of `orders`; M9 `admin`; M10 `adoption-transfer`), and `users` is covered by `UserEndpointTests`. Not ported: the five `assistant-*` suites (out of scope), and `validation` — eight Zod-schema cases; the equivalent FluentValidation rules exist but not every one is pinned by a test. They are the specification — port each module's as you build it |
| | ~~M5 and M6 have no endpoint suites.~~ **Done in release hardening**: `VetEndpointTests` and `StoreEndpointTests`, including S9 and the price-tampering refusal over HTTP |
| ⚠ | **Refills spent on a cancelled order are not given back.** Checkout spends them per unit; cancellation restocks the goods but cannot return the refills, because nothing records *which* prescription a line drew on — that wants an `order_items."prescriptionId"` column (a schema change). The direction is safe — it under-authorises, never over — but an owner who cancels has to ask their vet to renew. Decide before real customers do it |
| ❓ | **Confirm "one refill per unit".** The owner's decision says "decrement when an Rx line is bought" without saying whether a line of three bags spends one refill or three. Implemented as three, because one-per-line lets a single refill cover a 99-bag line. One constant to change in `PrescriptionCover` if the intent was the other |
| | ~~REQUIREMENTS C14 — the booking cancellation window.~~ **Settled 2026-09-22: §11.1 as written, no cutoff.** Revisit alongside cancellation *penalties* when M7 brings payments and refunds — a cutoff with no money behind it is a rule with no consequence. See §5 |
| | ~~C13 is half-wired.~~ **Done in M7**: `priority_booking` shortens the lead time to 2 hours on bookings and appointments, read by `IEntitlementService` in the request |
| | ~~V5 is unwired.~~ **Done in M7**: a member's appointment records `discountPct` 20 and the discounted `feeCents`, snapshotted |
| | ~~M6 must decrement `refillsLeft` when an Rx line is bought.~~ **Done in M6**, in the order's transaction alongside the stock — see §3. REQUIREMENTS P9 is closed on both sides |
| | ~~M7 owns three things M6 left at the safe default, plus retryable refunds.~~ **Done in M7** — free shipping in the quote, the consult discount, priority booking; refunds write a pending row before the provider is called and are retried |
| | ~~Notifications for order milestones are M8's.~~ **Done in M8** — `OrderLifecycle.MoveAsync` raises them inside the move's transaction; the fulfilment suite's "notifies the customer" case is ported |
| | **Run the fulfilment job on one instance** — documented in `deploy/README.md` §5 (`Fulfilment__Enabled=false` on the others). The notification drain and the webhook are safe on every instance |
| | Catalogue text search is `ILIKE` — a sequential scan, fine at 25 products. At catalogue scale it wants a `pg_trgm` index (a schema change) |
| ⚠ | **A pet that has died cannot be removed.** Deleting is blocked once the animal has vet visits or health records, because all three FKs onto `pets` cascade and an owner must not delete records their vet authored. Needs a soft delete (`deletedAt`) and a decision about what a bereaved owner still sees — `STATUS.md` §3 has the reasoning |
| | `AccessServiceTests` still inlines the active-prescription rule as SQL. `IMedicalRecordRepository.ListAuthorizedProductSlugsAsync` now exists — swap the helper for a call to it so there is one definition in the tests too |
| | Google OAuth is implemented but unconfigured, so untested against the real provider. Set `Auth:Google:ClientId`/`:ClientSecret` and add `http://localhost:5173/api/v1/auth/google/callback` as an authorised redirect URI |
| | ~~`db/petapp_at_last_release.sql` is gitignored.~~ **Committed** so CI can run `verify.sh`; ARCHITECTURE §2 step 1 says when to replace it |
| | ~~No CI.~~ **`.github/workflows/ci.yml`**: PostgreSQL 18 service, `verify.sh`, a NuGet vulnerability gate, `dotnet test`; and for the SPA `npm ci`, build, `oxlint --deny-warnings`, `npm audit --audit-level=high`. Every step was run locally; **the workflow itself has not run on GitHub yet** — it will on the next push |
| | ~~Nothing builds the SPA into `wwwroot`.~~ Moot: the deployment is two sites (the SPA is its own). `deploy/publish-iis.ps1` now publishes both and keeps the server's `config.js` and `appsettings.Production.json` |
| | ~~Vulnerable transitive packages.~~ **Gone**: Respawn 6.2.1 pulled Microsoft.Data.SqlClient 4.0.5 → Azure.Identity 1.3.0; Respawn 7.0.0 needs neither. `System.Drawing.Common` was no longer in the graph. `npm audit` fixed one dev-only finding (`source-map-js`) |
| | ~~`verify.sh` cannot run in CI.~~ It can: the baseline is committed (the option chosen over a mode that skips the delta half, which would test nothing) |
| | ~~One 847 kB bundle.~~ **Route-level splitting** (`web/src/lazyPages.ts`): the entry chunk is 404 kB (120 kB gzipped), every page but home/login/signup/404 loads on first visit, plus a 234 kB shared chunk (framer-motion) |
| | **The parity pass's three API questions — decided 2026-10-10.** (1) **Clinic phone: yes.** `vet_profiles."clinicPhone"` (db/changes/003), on the wire as `clinic.phone`, set by the vet on their profile form, shown as a `tel:` link in the emergency panel. Not backfilled from `users.phone`, so a live database never publishes a vet's personal number; the dev seed carries clinic numbers. (2) **Allergen flags on store cards: no.** The product page and cart show the server's finding; the catalogue search takes no pet. (3) **Reviewer names for signed-out visitors: yes.** `GET /users?ids=` is public, like `GET /users/{id}` — the public projection only, capped at 50. The unfiltered listing still needs a session and a Development host. Both pinned by tests (`VetServiceTests`, `UserEndpointTests`) |
| | **Dashboards read the first 100** bookings, appointments and orders (the API's page maximum), newest first, and split them client-side as the reference did with unpaginated arrays. Fine at demo scale; a user with more than 100 bookings would not see the oldest in "Past". **Since §3-D the cards, the calendar and the upcoming list no longer depend on this** — they are counted and windowed by the API; only the request/schedule/past lists still read the hundred |
| | **The dev seed's bookings and appointments are all in June–July 2026**, so on `petapp_dev` today every "Upcoming" card reads 0 and the current month is empty; page back to July to see the calendar populated. Not changed, because the suites pin the seed's dates. **The seed's published availability is July 2026 too** — every other vet and caretaker has nothing bookable until they publish days in the editor (§3-AV). On `petapp_dev`, Dr Ruiz now has Mon–Fri published to early January |
| | **The header flickers if a page comes to rest at about 8px of scroll.** Found during the §3-D walk, there before it: `useScrolled(8)` shrinks the header past 8px, which shortens the page, which can pull the scroll back under the threshold — a 1px loop. Only at that exact resting point; a hysteresis (e.g. on at 16px, off at 4px) would end it |
| | ~~**Guests who never claim stay forever**~~ **Erased 90 days after their last booking since GDPR Phase 5 (D9).** (§3-G) There is still no CAPTCHA on the two public guest routes — only rate limits; decide before a public launch |
| | **The server now refuses bookings outside the published calendar** (§3-G), signed in or not. On `petapp_dev` only Dr Ruiz has future days, so **no caretaker can be booked until they publish days in the editor** |
| | `web/src/assets/{hero.png,react.svg,vite.svg}` are Vite template leftovers. The landing page uses the reference's Unsplash hero (`HERO_PHOTO`), not `hero.png`, so all three can go |

| ❓ | **R7 — who may override the live-engagement refusal.** Built as the reference: the shelter, explicitly, after the dashboard names what is in the way; and any live booking or vet appointment refuses, not only boarding. If R7's "staff override" meant support staff only, it is a check in `AdoptionTransferService.CompleteAsync` and a button in the console. §3-M10 has the reasoning |
| ❓ | **Four reference-screen gaps in adoption, left as the reference has them** (§3-M10; confirmed 2026-10-18 that the reference has every one — routes with no screen calling them, no paid-fee field, the same buttons, the same available-only search): no screen to create, publish or edit a listing, or to reverse an adoption (the API does all of it); the applicant's page cannot show that the fee is paid (would need `paymentStatus` on the applicant's view of an application — an API change); "Approve" offered on a brand-new application (always a 409) and "Decline" hidden once approved; "Not yet listed" includes animals whose listing is pending. The client chooses in `NEXT_PROMPT.md` §1 (D2) |
| ✅ | **Monitoring is done** (§3-MON, Phases 0–5): requests, errors, business activity and the booking and money leaderboards are recorded and shown, load-tested on 10M requests and 2M actions, and walked as admin, other staff and a customer. On a server: apply `008` (`deploy/README.md`, Database), then redeploy |
| 🟡 | **GDPR: Phases 0–7 built; production sign-off not met** — 11 of 19 Part F lines true; each open line, its evidence and who must act are in **`docs/gdpr-signoff.md`**, whose §5 is the pack for the lawyer (§3-GDPR, `GDPR_PLAN.md`). **Before the next review-server deploy**: add `"Email": { "Provider": "none" }` and a deleted-accounts register — `ConnectionStrings:Register` pointing at a database of its own, or `"Privacy": { "Register": { "Provider": "none" } }` — to its `appsettings.Production.json` (or the API will not start), and run `db/changes/009_own_images.sql`, `010_erasure.sql`, `011_privacy_requests.sql`, `012_retention.sql`, `013_legal.sql`, `014_staff_access.sql` and `015_privacy_lookup_indexes.sql` on `leash_review`, then publish the first terms, privacy notice and cookie policy from Admin → Legal (as pending legal review) — until then nothing is asked at signup but the age box. **The lawyer reviews `docs/legal/`** (the 16 questions in `lawyer-review-checklist.md`), `docs/processors.md`, `docs/breach-runbook.md` and `docs/staff-data-policy.md` before launch. **Run the breach tabletop drill with the client** (`docs/breach-runbook.md` §8) and fill in its contacts (§0). **U1** (the production host, database, backups and region) decides the backup system; the staging restore drill (`deploy/README.md`) runs once it exists. The accountant (D3) and the lawyer (B1, U6, U7) confirm the answers Phase 3 was built on; the lawyer confirms Phase 4's Art. 15(4) limits and identity checks. Give the person who answers privacy requests the `privacy` staff role. Owner action for real email: add the Resend sending domain in the EU region (U2). Waiting on people, not code: the owner's answers to **U4** (who runs caretaker background checks, what is kept), **U8** (IIS access logs on the review PC, tunnel logs) and **U9** (staff exports, who holds database credentials); the client's **D1–D17**; the lawyer's review of `docs/personal-data.md` (legal bases, all provisional) and `docs/dpia-screening.md` (DPIA or a reasoned decision not to). Found in Phase 0 and **not fixed yet**: **G22** — the background-check note (waits on U4; kept 6 years since Phase 5). **A new column, integration, cookie, browser store or web package now needs its map rule in the same commit**, or `PersonalDataCoverageTests` fails |
| ⚠ | **`npm audit --audit-level=high` fails on two findings that predate §3-MON**: `vite` 8.3.0 (fixed in a patch release, `npm audit fix`) and `zod` 3.x (fixed only in 4.x, a breaking upgrade for the forms). CI runs that audit, so the next push fails there until they are dealt with. Not changed: the zod upgrade wants its own pass over every form schema |
| ⚠ | **No payment has ever gone through Stripe — in this build or in the reference.** Checked 2026-10-18: the reference had real Stripe code but ran `LEASH_PAYMENTS=demo` with no keys; this build is the same (`Payments:Provider` unset → demo, no keys, the publishable key empty in `config.js`). Orders, Leash Plus, the adoption fee, refunds and the webhook are tested with fakes and Stripe.net's signature check only. Going live is configuration (`deploy/README.md` §4) plus a test-mode purchase of each kind — `NEXT_PROMPT.md` §3 A |
---

## 5. Decisions already made — don't re-litigate

| | |
|---|---|
| Three projects, controller/service/repository, DI | Revised from the plan's original single-project Minimal-API layout, at the owner's direction |
| Dapper inside repositories only. No EF Core, no Dapper.Contrib | Hand-written SQL |
| No generic `IRepository<T>` | One interface per aggregate |
| bcrypt cost 10 | Not Argon2id — the seeded `$2b$` hashes must keep verifying |
| Integer cents in storage | USD decimals only where the existing DTO contract already does |
| Enum-like values as `text`/`text[]` | No PostgreSQL `ENUM` types |
| Plain `.sql` change scripts, no migration tool | Master + `changes/`, reconciled by `verify.sh` |
| `refillsLeft`: 0 = exhausted, null = no limit. **M6 decrements it inside the checkout/order transaction, alongside stock** | Owner's call, 2026-09-22. REQUIREMENTS P9 settled; M3 closed the read side |
| Deleting a pet with clinical history stays a **409** | Owner's call, 2026-09-22. Soft delete / archival is a later pass, not a regression to fix |
| **No booking cancellation cutoff.** §11.1 as written: either party cancels from any non-terminal state | Owner's call, 2026-09-22. REQUIREMENTS C14 deferred to M7, where cutoffs and penalties get designed together |
| **C14 decided: no penalty, a warning inside 12 hours.** Cancelling stays free and always allowed (§11.1). When the booking starts within 12 hours, the person cancelling is warned before it goes through — a confirmation, not a refusal and not a fee | Owner's call, 2026-10-10; **vet appointments get the same warning** (owner, 2026-10-17). Built in M7 (`web/src/lib/cancellation.ts`). The server rule does not change |
| Cursor pagination on every list endpoint | From M4. No endpoint loads an unbounded set. One shared implementation in `Persistence/Cursor.cs` from M5 |
| **A vet review is one-directional**: the owner reviews the vet, never the reverse | REQUIREMENTS V10. Not a missing feature and not a symmetry to restore later — a clinician's rating of the client, attached to the animal's record and read by whoever treats it next, is a different product. `ReviewKinds` exists for this |
| **Completing a visit requires a summary.** There is no status button for `completed` | M5. The summary endpoint is the only way in, and it writes the records in the same transaction. A consultation marked done with no clinical record is a hole in the patient's history nothing would notice |
| **The week-4 checkpoint and first deploy were skipped** | Owner's call, 2026-10-09: build the landing page and carry on to M6. The risk `BUILD_PLAN.md` §7 names — deployment problems found late — is accepted and moves with the work; the known deploy blockers are the ⚠ items in §4 |
| **The one-refill-per-unit reading of P9** | Implemented 2026-10-10, **pending the owner's confirmation** (§4) |
| **`verificationStatus` is set by staff, never by the vet** | REQUIREMENTS V11. Enforced by absence — not on the patch DTO, not in the `UPDATE`. M9 gives staff the control |
| Dual auth from M1 | Cheap now, a rewrite later |
| AI assistant, pgvector, Redis, Docker | Out of scope |
