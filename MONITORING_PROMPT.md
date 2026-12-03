# Leash — prompt for the admin monitoring dashboard, Phases 3–5

**Status.** All six phases are done (2026-11-28); the dashboard is finished.
The Phase 5 opener below is kept as the record of what was asked. Part F's
database notes still apply; `008_monitoring_filter_indexes` came after them
(STATUS §3-MON "Phase 5", `deploy/README.md` Database).

**How it was used.** Phases 0–4 were done. The Phase 5 opener below was pasted into a new
chat. It tells the session to read this file, which carries everything else.
Part F explains what happened to the database and how to use the scripts; it
is written for the owner as well as the session.

> This repo is Leash, a pet-care app. We are building the admin monitoring
> dashboard in phases; Phases 0–4 are done and committed on main_newDev
> (latest eb90c05). Before anything else read AGENTS.md, HANDOFF.md §0,
> STATUS.md §3-MON (Phases 0–4 "what landed"), ARCHITECTURE.md and
> MONITORING_PROMPT.md (Part D is this phase; Parts E and F are the rules and
> the database notes). The app is API/ (.NET 10), web/ (React + Vite) and db/
> (PostgreSQL 18); the root folders (app/, lib/, components/, prisma/, tests/)
> are the old reference app — never edit or run them.
>
> Then do **Phase 5 (load test, final walk, docs)** as MONITORING_PROMPT.md
> Part D describes. Show me a short plan first (the data you will generate and
> its distributions, the reads you will time, and anything you would change),
> wait for my OK, then carry it out:
>
> - Build a scratch database `leash_load` from db/petapp.sql (never
>   petapp_dev), create partitions for the last 30 days and 12 months with
>   leash_ensure_partition(...), and fill it with generate_series: 10M
>   api_requests over 30 days, 2M activity_events over 12 months, 50k error
>   events, plus enough bookings, vet_appointments and payments for the Phase 4
>   business endpoint. Realistic skew: a few busy routes, a few busy users;
>   rows in time order, as real ones arrive. You are not a superuser, so
>   session_replication_role is refused; in a scratch DB you may drop its
>   foreign keys instead.
> - EXPLAIN (ANALYZE, BUFFERS) every monitoring read — requests list,
>   api-series at each bucket size, api-routes, errors list and detail,
>   activity list (including the userId actor-or-subject UNION ALL with other
>   filters), and /admin/monitoring/business — and time each through the API
>   pointed at leash_load. Targets: a list page < 150 ms, a chart < 300 ms. Fix
>   with an index (change script 008, procedure in Part F5) or the query shape
>   — never by removing the time window.
> - Run the telemetry maintenance job against leash_load and check that
>   dropping a day's partition takes milliseconds.
> - Walk every monitoring page (Monitoring incl. "Bookings and money", Errors,
>   Activity, API requests, an error's page, the admin user page's Activity
>   section) as Priya (admin, works), Tom, Rosa (other staff — refused) and
>   Maya (customer — refused), at 1280 px and 390 px. The seed's bookings are
>   mid-2026, outside the page's ranges: insert clearly-prefixed walk rows
>   dated this week and delete them afterwards.
> - Then drop leash_load, put back every petapp_dev row you wrote, and update
>   the docs: STATUS §3-MON (final, a Phase 5 section with the measured
>   numbers), HANDOFF §0, ARCHITECTURE if a convention changed,
>   deploy/README.md for anything the server needs, and this file's phase
>   table.
>
> Note: two small doc edits are uncommitted — STATUS.md §4's open-items line
> (monitoring "Phase 4 of 5") and this opener in MONITORING_PROMPT.md. Keep
> both, mark monitoring done in STATUS §4, and include them in this phase's
> commit.
>
> `dotnet test` (1342 at the end of Phase 4, ~20 min — run it in the
> background), `npm run build`, `npx oxlint src --deny-warnings` and
> `./db/verify.sh` must all pass. Commit once, as rehman427 with **no
> Co-Authored-By line**; don't push. I may already have the API (:5001) and
> Vite (:5173/5174) running — check the ports and use mine; never stop my
> servers, and stop any you start by process tree.

---

## Part A — where things stand (2026-11-28)

### What the client asked for

An admin-only monitoring area with: an **Overview** (API success and failure
graphs; leaderboards — which owner books most, which vet and caretaker are
booked most, which owner spends most, which vet and caretaker earn most);
**Activity** (every business action — a user books a vet, a vet declines, a
user cancels, a caretaker accepts, a vet adds days — recorded properly, then
shown with filters by user and by action, paginated, fast as it grows);
**Errors** (anything that fails or breaks, same filters); **API requests**
(every call, its status, who called it, IP, and source — web now, mobile apps
later). "Scalable, secure, and it should look beautiful."

### The owner's decisions (2026-11-28) — do not re-open

| | |
|---|---|
| **Access** | The whole monitoring area is **admin only** — the `admin` staff role, checked in the **service** by `StaffGate` (D1), 403 naming the role (D2). Not support, finance or ops; never customers |
| **Retention** | API requests **30 days**; errors **90 days**; **activity indefinitely**; hourly API summaries **13 months** |
| **Charts** | **Recharts 3.10.1** (pinned, with `react-is` 19.3.0), loaded only in the monitoring page's lazy chunk. Nowhere else |
| **Browser errors** | Included, with nothing sensitive (no passwords, tokens, owner or pet details) |

### The phases

| | | |
|---|---|---|
| 0 | Schema `006`, partition + retention job, trusted-proxy IP fix, `IRequestContext` | ✅ `789edd0` |
| 1 | Request log, **Monitoring** page (tiles, success / failure / p95 charts, routes), **API requests** page | ✅ `1fc0798` |
| 2 | Error log: exception handler (500 in the envelope), logged errors, browser crashes, **Errors** tab | ✅ `6f57d39` |
| 3 | Activity — Part B | ✅ `ccd67da` |
| 4 | Business charts: booking and money leaderboards, more tiles — Part C | ✅ the commit after `ccd67da` |
| 5 | Load test, final walk, docs — Part D. Chart queries reshaped, schema `008` (five filter indexes); STATUS §3-MON "Phase 5" | ✅ the commit after Phase 4's |

### What exists — the map

| | Files |
|---|---|
| Schema | `db/changes/006_monitoring.sql` (Part F) |
| Partitions + retention | `Leash.Core/Services/TelemetryMaintenance.cs`, `Repositories/TelemetryMaintenanceRepository.cs`, `Persistence/TelemetryPartitions.cs`; run by `Leash.Api/Jobs/TelemetryMaintenanceWorker.cs` |
| Who is calling | `Leash.Api/Http/NetworkSetup.cs` (`ClientIp.Of`, trusted proxies), `Http/ClientSource.cs` (`ClientSource`, `HttpRequestContext`), `Leash.Core/Services/Interfaces/IRequestContext.cs` |
| Request log | `Http/RequestLogMiddleware.cs` (+ `QueryRedaction`), `Jobs/RequestLogWriter.cs`, `Leash.Core/Services/MonitoringService.cs` (`ApiRequestLog`, `LatencyBuckets`, `MonitoringService`), `Repositories/MonitoringRepository.cs` |
| Error log | `Http/ErrorCapture.cs` (`ApiExceptionHandler`, `ErrorLogLoggerProvider`, `ErrorCapture.PageTemplate`/`Suppress`), `Controllers/ClientErrorsController.cs`, `Jobs/ErrorLogWriter.cs`, `Leash.Core/Services/ErrorLog.cs`, `ErrorFingerprint.cs` (+ `ErrorScrubber`) |
| Admin API | `Controllers/MonitoringController.cs` — `GET /admin/monitoring/requests`, `/api-series`, `/api-routes`, `/errors`, `/errors/{fingerprint}`, `PATCH /errors/{fingerprint}` |
| Web | `web/src/api/monitoring.ts`, `api/clientErrors.ts`, `lib/errorReporting.ts`, `components/RouteErrorPage.tsx`, `components/admin/monitoring/` (`ApiCharts.tsx` — the only Recharts import — and `format.ts`), `pages/admin/AdminMonitoringPage.tsx`, `AdminRequestsPage.tsx`, `AdminErrorsPage.tsx`, `AdminErrorDetailPage.tsx`; tabs in `components/admin/AdminShell.tsx` (`role: "admin"`) |
| Tests | `TelemetryMaintenanceTests`, `RequestContextTests`, `ClientIpTests`, `MonitoringServiceTests`, `MonitoringEndpointTests`, `ErrorLogTests`, `ErrorMonitoringTests`, `ErrorEndpointTests` |

### How the three logs are written — the design every phase follows

| | Activity (Phase 3) | Errors (done) | API requests (done) |
|---|---|---|---|
| May a row be lost? | **Never** | Rarely | Under overload |
| Written | **Inside the action's own transaction**, like `IAuditLog` — never queued | Bounded queue → `ErrorLogWriter` | Bounded queue → `RequestLogWriter` (binary `COPY`) |
| Table | `activity_events`, **monthly** partitions, kept forever | `error_groups` + `error_events`, 90 days | `api_requests`, **daily** partitions, 30 days; `api_stats_hourly` 13 months |

---

## Part B — Phase 3: activity (the biggest phase)

### What to build

1. **`IActivityLog`** in `Leash.Core` (beside `IAuditLog`):
   `RecordAsync(ActivityEntry entry, ITransactionScope scope, CancellationToken ct)`.
   **The scope is required** — an action and its record commit together or
   not at all. It stamps `ip`, `source` and `requestId` from
   **`IRequestContext`** (built in Phase 0 for this; `SystemRequestContext`
   in jobs and service tests gives `source = system`, no IP) and
   `occurredAt` from `Ids.Now()`.
2. **The table exists** (`activity_events`, 006): `id` bigint identity,
   `occurredAt`, `actorUserId` (null for system), `actorRole`
   (`owner | caretaker | vet | shelter | staff | guest | system`), `action`
   (`booking.accepted`), `category` (`booking`), `targetType`, `targetId`,
   `subjectUserId` (**the other party** — the owner a vet declined — so a
   user's filter finds actions done *to* them), `summary` (one readable line),
   `metadata` jsonb (small: `{ from, to, priceCents, days }`), `ip` inet,
   `source`, `requestId`. **Primary key is (`id`, `occurredAt`)** — required on
   a partitioned table. Indexes already exist for: (`occurredAt` desc, id
   desc), (`actorUserId`, `occurredAt`), (`subjectUserId`, `occurredAt`),
   (`action`, `occurredAt`), (`category`, `occurredAt`), (`targetType`,
   `targetId`, `occurredAt`). **No schema change should be needed.**
3. **Record every successful state change**, inside the same transaction as
   the change. Many services already open a `IUnitOfWork` scope and call
   `INotifier` / `IAuditLog` inside it — record beside those. Where a method
   writes without a scope today, give it one (ARCHITECTURE §2 step 5). The
   catalogue to start from (confirm against the services; show it in the plan):

   | Category | Actions |
   |---|---|
   | auth | `user.signed_up`, `user.signed_in`, `user.signed_out`, `user.password_reset`, `user.email_verified`, `guest.claimed` (set-password) |
   | booking | `booking.requested` (and `guest_booking.requested`), `.accepted`, `.declined`, `.cancelled`, `.started`, `.completed` |
   | appointment | `appointment.requested` (and the guest one), `.confirmed`, `.declined`, `.cancelled`, `.rescheduled`, `.completed` (the visit summary) |
   | availability | `availability.vet_saved`, `availability.caretaker_saved` — metadata: days opened, days closed, the date range |
   | profile | `caretaker_profile.updated`, `vet_profile.updated`, `shelter_profile.updated`, `user.updated` |
   | pet | `pet.created`, `.updated`, `.deleted`, `medical_record.added`, `.deleted` |
   | order | `order.placed`, `.cancelled`, `.status_moved` (ops and the fulfilment job, actor `system`), `.refunded` |
   | membership | `membership.started`, `.cancelled`, `.resumed` |
   | adoption | `listing.*`, `application.submitted`, `.approved`, `.declined`, `.withdrawn`, `adoption.fee_paid`, `.completed`, `.reversed` |
   | message / review | `message.sent`, `review.posted` |
   | admin | every audited staff action as `admin.<the audit action>` (the audit log stays as it is) |

   **Not recorded:** reads, and **failed attempts** (a refused login, a 409).
   Those are in the request log already; recording failed logins in a table
   kept forever would let a brute-force attack fill it. Say so in the plan.
4. **Privacy:** `summary` names the people involved by name, never email or
   phone ("Dr Naomi Ruiz declined Maya Chen's visit"); never message text,
   review text, health-record content or payment details in `summary` or
   `metadata`. The page is admin only.
5. **The coverage test** (the guarantee the client asked for): enumerate every
   controller action with `[HttpPost]`, `[HttpPatch]`, `[HttpPut]` or
   `[HttpDelete]` by reflection, and fail if one is in neither (a) a map of
   action → the activity it records, nor (b) an explicit, commented list of
   exceptions (`POST /auth/login` is in the map; `POST /client-errors`,
   `POST /notifications` (mark read), `POST /orders/quote`, the webhook and
   `/auth/refresh` are exceptions). A new endpoint then cannot silently go
   unrecorded. Plus endpoint tests that walk the main journeys and assert the
   rows.
6. **Reads (admin only):** `GET /admin/monitoring/activity` — filters
   `userId` (**actor or subject**: `actorUserId = @u OR subjectUserId = @u`,
   two index scans, or `UNION ALL` if the planner prefers), `role`,
   `category`, `action`, `targetType` + `targetId`, `source`, `from`/`to`
   (default the last 7 days, max 366); keyset on (`occurredAt`, id); 50 a
   page (max 100); total capped at 10,000; `statement_timeout` 5 s, like
   `MonitoringRepository.ListRequestsAsync`. `GET /admin/monitoring/activity/actions`
   — the catalogue, for the filter dropdown.
7. **Screens:** an **Activity** tab (admin only, between Errors and API
   requests): filters in one row (the window first), the user filter by id
   (or a search-by-email box that resolves to an id through
   `GET /admin/users?q=`), a timeline list (time, actor, action badge,
   summary, the target as a link: booking → `/booking/:id`, appointment →
   `/appointments/:id`, pet, order, user → the admin user page), row detail
   with metadata, IP, source and request id. On the admin **user detail page**,
   an "Activity" section showing that user's timeline (as actor or subject).

### Phase 3 performance notes

- The insert rides inside transactions that already exist — one extra row
  per action, no extra round trip if issued in the same scope.
- A month's partition is created two months ahead by the maintenance job, so
  inserts normally land in their partition, not the default.
- Queries must always carry the time window, so only the touched months'
  partitions are read. Check with `EXPLAIN (ANALYZE, BUFFERS)` on the Phase 5
  load database.

---

## Part C — Phase 4: the business charts (Overview)

On the existing **Monitoring** page, under the API charts (or a second
section with its own heading). Same range control and the same comparison
with the previous span.

| Chart | Definition — follow the owner's payment rule |
|---|---|
| **Owners who book most** | count of `bookings` + `vet_appointments` per `ownerId` created in the window, **excluding declined and cancelled** by default (a toggle includes them); top 10, horizontal bars |
| **Vets booked most** | `vet_appointments` per `vetId`, same rules |
| **Caretakers booked most** | `bookings` per `caretakerId`, same rules |
| **Vets who earn most** | sum of `feeCents` of **completed** appointments — vets are paid offline and *completed counts as paid* (owner's rule; the vet dashboard already counts it this way, `DashboardRepository`) |
| **Caretakers who earn most** | sum of `priceTotalCents` of **completed** bookings (not charged through Leash; say so on the chart, as the dashboard cards do) |
| **Owners who spend most** | **stacked**: through Leash = `payments` captured less `amountRefundedCents` (store, Leash Plus, adoption fees), plus settled offline = completed care above. Two segments, one bar per owner, a legend, and a toggle for each |
| **Tiles** | bookings and visits in the window, completed care value, Leash takings net of refunds — each against the previous span |

- **Integer cents everywhere**; divide by 100 in one place in the web app.
- **Indexes:** today `bookings` and `vet_appointments` have indexes on
  `ownerId`, `caretakerId`/`vetId`, `petId` — **none on `createdAt`**.
  Time-windowed leaderboards over a large table will want
  `bookings ("createdAt")` and `vet_appointments ("createdAt")` (or
  `(status, "createdAt")`). Prove it with `EXPLAIN` on the Phase 5 data;
  if needed that is **change script `007`** (Part F explains how). `payments`
  already has (`userId`, `createdAt`).
- **Which time?** Use `createdAt` for "booked" (the moment of booking) and say
  so in the chart's caption; earnings by `startDateTime` would put next
  month's visits into this month's earnings.
- Each bar links to the Activity tab filtered by that user (Phase 3).
- Colours: one series per chart (categorical slot 1, `#2a78d6`), the stacked
  spend chart slots 1 and 2 (`#2a78d6`, `#eb6834`) — run the dataviz
  validator again (`dataviz` skill) and keep the legend and a table view.

---

## Part D — Phase 5: load test, walk, docs

- Build a **scratch database** `leash_load` from `db/petapp.sql` (never
  `petapp_dev`), create partitions for the last 30 days and 12 months with
  `SELECT leash_ensure_partition(...)`, and fill it with
  `generate_series`: **10 million** `api_requests` across 30 days, **2
  million** `activity_events` across 12 months, 50,000 error events,
  realistic distributions (a few busy routes, a few busy users).
- Run each read with `EXPLAIN (ANALYZE, BUFFERS)` and with the API pointed at
  it. Targets: **a list page < 150 ms, a chart < 300 ms**. Fix with indexes
  (a change script) or query shape, never by removing the time window.
- Run the maintenance job against it and check that dropping a day's
  partition takes milliseconds.
- Walk every monitoring page as Priya (admin), Tom and Rosa (other staff —
  refused), Maya (customer — refused), at 1280 px and 390 px. Then **drop
  `leash_load`** and put any `petapp_dev` rows you wrote back.
- Docs: STATUS §3-MON (final), HANDOFF §0, ARCHITECTURE if a convention
  changed, `deploy/README.md` for anything the server needs.

---

## Part E — rules and traps (read before writing code)

**Repository rules** (AGENTS.md, FEATURE_PROMPT.md §3): authorization in the
API on every request; one error envelope (`ApiResults`; a 500 now comes from
the exception handler as `{ error, requestId }`); a write touching more than
one row runs in one transaction; integer cents; timestamps
`yyyy-MM-ddTHH:mm:ss.fffZ`; every list keyset-paged; all routes under
`/api/v1/`; `Leash.Core` never references ASP.NET Core; tests first; commit as
**rehman427**, **no Co-Authored-By**, never push.

**Monitoring-specific:**

- **Admin only, in the service.** `gate.RequireAsync(caller, StaffRoles.Admin)`
  first thing in every monitoring method; the controller maps the
  `AdminRefusal` (NotStaff → 403, NotFound → 404).
- **Every log query has a time window and `SET LOCAL statement_timeout = '5s'`**,
  totals capped at 10,000 (`totalCapped`). Copy `MonitoringRepository`.
- **Ids in the log tables are bigint identities**; keyset on
  (`occurredAt`, `id`) newest first; cursors via `Cursor.EncodeParts`.
- **The caller's IP is `ClientIp.Of(HttpContext)`** (or `IRequestContext.Ip`
  in Core) — never a header. `Network:TrustedProxies` decides which proxies
  may name the client.
- **A cancelled request is not an error** — 499, never 500.
- **Never log or store** bodies, cookies, `Authorization`, passwords, tokens,
  emails in free text; `QueryRedaction` and `ErrorScrubber` exist — reuse
  them for anything free-text.
- **Tests:** `LeashApp` turns the request and error writers off
  (`Telemetry__Requests__WriterEnabled`, `Telemetry__Errors__WriterEnabled`)
  and the maintenance job (`Telemetry__Maintenance__Enabled`); flush
  `IApiRequestLog` / `IErrorLog` yourself. **Tests that create partitions use
  their own far-off years** (Respawn empties tables but does not drop them).
  Staff sign-in in endpoint tests: copy u1's password hash onto u21–u23 (see
  `MonitoringEndpointTests.InitializeAsync`). `LeashApp` trusts `10.0.0.0/8`.
- **Dapper sends `TimeSpan` as SQL `time`** — pass seconds and use
  `make_interval(secs => @x)`.
- **The SPA's GETs carry no custom header** (so no CORS preflight). Don't add
  one to `api/_client.ts`.
- **Recharts is imported only by `components/admin/monitoring/ApiCharts.tsx`**
  (and any new chart file imported only by lazy monitoring pages). Check the
  build output: the entry chunk must not grow by the library.
- **`node -e` with JSX or apostrophes and long heredocs break in the Bash
  tool** — write scripts to the scratchpad with the editor. A `sed` with
  `\n` inside a replacement mangles JavaScript regexes.
- Headless walks: `playwright-core` from the root `node_modules`, Chrome at
  `C:/Program Files/Google/Chrome/Application/chrome.exe`; staff password is
  `STAFF_PASSWORD` in the root `.env.local` — read it in the script, never print it.

**Accounts:** admin `priya.raman@example.com`; support + finance
`tom.okafor@example.com`; ops `rosa.delgado@example.com` (all
`STAFF_PASSWORD`); customers `maya.chen@example.com` (u1),
`daniel.reyes@example.com` (u2), password `leashdemo123`.

**Verify before calling a phase done:**

```bash
cd API && dotnet test                                  # 1342 at the end of Phase 4; see HANDOFF §0 for the latest
cd web && npm run build && npx oxlint src --deny-warnings
./db/verify.sh                                         # ✓ IDENTICAL
```

Stop the API before building (it locks `Leash.Core.dll`). The full suite takes
7–13 minutes; run it in the background.

**Open items to keep in mind:** `npm audit --audit-level=high` fails on
`vite` 8.3.0 (patch fix) and `zod` 3.x (4.x is a breaking upgrade) — both were
already installed; CI runs that audit. The IIS redeploy still needs the
owner's elevated shell (`.\deploy\publish-iis.ps1`).

---

## Part F — the database: what happened, and how to use the scripts

*Written for the owner as much as for the next session.*

### F1. What changed

**One change script: `db/changes/006_monitoring.sql`** (Phase 0, commit
`789edd0`). Phases 1 and 2 changed **no schema**. It added:

| Object | What it is | Kept |
|---|---|---|
| `api_requests` | Every API call. **Partitioned by UTC day** (`api_requests_p20261128`), plus `api_requests_default` | 30 days — whole days are dropped |
| `api_stats_hourly` | Per hour × route × method × status class × source: count, duration sum and max, a 10-bucket duration histogram. What the charts read | 13 months |
| `error_groups` | One row per problem (fingerprint): title, status open/resolved/ignored, count, first/last seen | 90 days after last seen |
| `error_events` | Every occurrence of an error | 90 days |
| `activity_events` | Business actions (Phase 3 writes it). **Partitioned by UTC month** (`activity_events_p202611`), plus `activity_events_default` | **Forever** |
| `leash_ensure_partition(parent, name, from, to)` | Creates one partition; if rows for that range are waiting in the default partition, moves them in first. Returns true if it created one | — |
| `leash_add_counts(a, b)` | Adds two count arrays element by element (the duration histograms) | — |

No foreign keys onto `users` from these tables, on purpose: a log must never
block deleting or scrubbing an account, and must outlive what it describes.

**Where it was applied:** `petapp_dev` and `leash_review` (both now at
`006_monitoring`), and `db/petapp.sql` (the master) was regenerated to match.
`petapp_test` is rebuilt from the master by every test run.

**The master's header changed:** it now says 37 tables and how to regenerate
it (below). Its trailing block lists `006_monitoring` among the scripts it
already contains.

### F2. Partitions are created by the app, not by scripts

A change script must build the **same** schema whatever day it runs, so `006`
creates only the parent tables and their **default** partitions. The dated
partitions are created by the **telemetry maintenance job**, which runs inside
the API 5 seconds after start and then every 6 hours
(`Telemetry:Maintenance:IntervalMinutes`, default 360):

- creates `api_requests` partitions from **yesterday to 3 days ahead** and
  `activity_events` partitions for **this month and the next 2**;
- drops `api_requests` day partitions that are entirely older than 30 days
  (only names it made — never the default, never one you attached by hand);
- deletes old rows from `error_events` (90 d), `error_groups` (not seen in 90 d),
  `api_stats_hourly` (13 months) and stray rows in `api_requests_default`
  (30 d), 5,000 at a time;
- never touches `activity_events` rows.

It is safe on every server (a PostgreSQL advisory lock — one runs, the
others skip), and each partition change waits at most 5 s for its lock.
**If the job never runs, nothing breaks**: rows land in the default
partitions, and the next run moves them into place.

Settings (`appsettings.Production.json` or environment variables with `__`):
`Telemetry:Maintenance:Enabled`, `Telemetry:Maintenance:IntervalMinutes`,
`Telemetry:Retention:ApiRequestDays` (30), `:ErrorDays` (90),
`:HourlyStatsMonths` (13), `Telemetry:Partitions:RequestDaysAhead` (3),
`:ActivityMonthsAhead` (2). Also `Telemetry:Requests:*`, `Telemetry:Errors:*`
(Enabled / WriterEnabled / QueueCapacity) and `Network:TrustedProxies` — see
ARCHITECTURE §8.

### F3. Putting it on another database (the server)

The server's database (`leash_review` on this PC) **already has 006**. For any
other database at `005`:

```bash
export PATH="/c/Program Files/PostgreSQL/18/bin:$PATH"
psql -U leash -h localhost -d <database> -c "SELECT script FROM schema_version ORDER BY 1;"   # what it has
psql -U leash -h localhost -d <database> -v ON_ERROR_STOP=1 -f db/changes/006_monitoring.sql
```

The script refuses to run twice ("Already applied on this database"), runs in
one transaction, and sets `client_encoding` itself. Then redeploy the API
(`.\deploy\publish-iis.ps1` from an elevated PowerShell); the job creates the
partitions within seconds of the API starting. A brand-new server uses
`db/petapp.sql` (which already contains 006), then `db/reference/*.sql`.

### F4. Looking at it

```sql
-- the partitions that exist now
SELECT c.relname FROM pg_inherits i JOIN pg_class c ON c.oid = i.inhrelid
WHERE i.inhparent IN ('api_requests'::regclass, 'activity_events'::regclass) ORDER BY 1;

-- rows that landed before their partition existed (should be 0 or near it)
SELECT (SELECT count(*) FROM api_requests_default) AS requests,
       (SELECT count(*) FROM activity_events_default) AS activity;

-- create a partition by hand (what the job does)
SELECT leash_ensure_partition('api_requests', 'api_requests_p20261201',
                              '2026-12-01T00:00:00Z', '2026-12-02T00:00:00Z');

-- sizes
SELECT relname, pg_size_pretty(pg_total_relation_size(oid)) FROM pg_class
WHERE relname LIKE 'api_requests%' OR relname LIKE 'activity_events%' OR relname LIKE 'error_%' ORDER BY 1;
```

### F5. Writing the next change script (`007`) — the procedure now

1. Write `db/changes/007_<name>.sql`: header comment, `SET client_encoding = 'UTF8';`,
   `BEGIN;`, the "already applied" guard, the change, `INSERT INTO schema_version`,
   `COMMIT;` (copy 006's shape). **Never** create a dated partition in it.
   Keep any text that is *stored* (`COMMENT ON`, defaults) **ASCII**.
2. Regenerate the master **from a scratch database, not `petapp_dev`**
   (`petapp_dev` has the job's dated partitions, which are not schema):

   ```bash
   export PATH="/c/Program Files/PostgreSQL/18/bin:$PATH" PGPASSWORD=devonly
   createdb -U leash -h localhost scratch_007
   psql -U leash -h localhost -d scratch_007 -v ON_ERROR_STOP=1 -q -f db/petapp.sql
   psql -U leash -h localhost -d scratch_007 -v ON_ERROR_STOP=1 -q -f db/changes/007_<name>.sql
   pg_dump -U leash -h localhost --schema-only --no-owner --no-privileges scratch_007 > dump.sql
   # new petapp.sql = the current header (top comment block) + dump.sql + the
   # schema_version block at the bottom with '007_<name>' added; then convert
   # CRLF to LF (pg_dump on Windows writes CRLF): tr -d '\r'
   dropdb -U leash -h localhost scratch_007
   ```
3. `./db/verify.sh` — must print `✓ IDENTICAL`. It builds one database from
   the master and one from `petapp_at_last_release.sql` + every script in
   `db/changes/`, and diffs them.
4. Apply `007` to `petapp_dev` and `leash_review` (F3), and say so in STATUS.
5. A new column on a table the dev seed fills positionally needs its value
   appended to every `INSERT` in `db/devseed/`.

### F6. What the sessions did to `petapp_dev` — and put back

- 006 applied (permanent, intended). The job has created day and month
  partitions there (intended; they will keep appearing).
- Every walk's rows were deleted afterwards: `api_requests`,
  `api_stats_hourly`, `error_events`, `error_groups`, the two `error.resolve`
  audit rows, and the walk sign-ins and reports in `rate_limit_hits`
  (`signin:client`, `client-errors`, `admin-write`). The monitoring tables
  were empty at the end of Phase 2; they fill as soon as you use the app.
- Guest-route walks in earlier sessions remain cleaned up (HANDOFF §0b).

### F7. Don't

- Don't regenerate `petapp.sql` from `petapp_dev`.
- Don't create or drop dated partitions in a change script.
- Don't delete from `activity_events` (kept forever by decision); archive a
  whole month later by `ALTER TABLE activity_events DETACH PARTITION …` if
  the owner ever asks.
- Don't edit `petapp_at_last_release.sql` by hand (ARCHITECTURE §2).
