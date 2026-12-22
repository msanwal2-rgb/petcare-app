# Leash — Architecture

How this codebase is put together, and how to add a feature to it.

`REQUIREMENTS.md` says **what** to build. `BUILD_PLAN.md` says **when**.
`STATUS.md` says what is **done**. This file says **how**, and it is the one to
read before writing code.

---

## 1. The three projects

```
API/
├── Leash.slnx
├── src/Leash.Api/          HTTP. Controllers, auth schemes, error envelope, JSON.
├── src/Leash.Core/         Models, repositories, services — and their interfaces.
└── tests/Leash.Api.Tests/  xUnit against both.

web/                        React + Vite SPA (TypeScript, Tailwind v4, React Router)
db/                         petapp.sql (master) + changes/ + reference/ + devseed/
```

**`Leash.Core` must never reference ASP.NET Core.** It takes the
`Microsoft.Extensions.*` *abstractions* only. This is not a style preference —
it is what makes the dependency arrow enforceable by the compiler rather than by
review. If you find yourself wanting an `HttpRequest`, an `IActionResult` or
`HttpContext` inside `Leash.Core`, the thing you are writing belongs in
`Leash.Api`, or it needs its input passed in as a plain value.

The reverse is fine and expected: `Leash.Api` references `Leash.Core`.

### The layers, and what each is allowed to know

| Layer | Knows about | Must not |
|---|---|---|
| **Controller** | HTTP: status codes, headers, cookies, the current `ClaimsPrincipal` | Contain a rule, touch SQL, or open a transaction |
| **Service** | Business rules, transactions, other services | Know it is being called over HTTP |
| **Repository** | SQL, Dapper, the table shape | Contain a rule, or decide what an error means |
| **Entity** | One table's columns | Have behaviour beyond mapping to a DTO |
| **DTO** | The wire contract (mirrors `web/src/types`) | Carry a column no client should see |

---

## 2. Adding a feature — the recipe

Every module from M2 onward follows the same seven steps. M1 (`Auth`, `Users`)
is the worked example; read `AuthController` → `AuthService` → `UserRepository`
once before starting, and the shape will be obvious.

### Step 1 — Schema, if the feature needs one

Write `db/changes/NNN_description.sql`. Every change script is self-guarding and
wrapped in a transaction:

```sql
BEGIN;

DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM schema_version WHERE script = 'NNN_description')
  THEN RAISE EXCEPTION 'Already applied on this database'; END IF;
END $$;

ALTER TABLE ...;

INSERT INTO schema_version (script) VALUES ('NNN_description');
COMMIT;
```

Then, **in the same commit**:

```bash
# apply to both local databases
psql -U leash -d petapp_dev  -v ON_ERROR_STOP=1 -f db/changes/NNN_description.sql
psql -U leash -d petapp_test -v ON_ERROR_STOP=1 -f db/changes/NNN_description.sql

# regenerate the master from a SCRATCH database (petapp.sql + the new script),
# never from petapp_dev — it holds the run-time partitions of the monitoring
# tables (§9 item 13), which are not schema
createdb -U leash scratch && psql -U leash -d scratch -f db/petapp.sql -f db/changes/NNN_description.sql
pg_dump -U leash --schema-only --no-owner --no-privileges scratch > /tmp/dump.sql
#   ...prepend db/petapp.sql's header, append the schema_version INSERT,
#   convert CRLF to LF (pg_dump on Windows writes CRLF), drop the scratch db

./db/verify.sh          # must print: ✓ IDENTICAL
```

Keep text that is **stored** — `COMMENT ON` strings, defaults — ASCII, or
start the script with `SET client_encoding = 'UTF8';` (006 does both). psql
on Windows reads a script in the console code page, so an em dash inside a
stored string arrives garbled and `verify.sh` reports drift. Comments in the
script itself are never stored and can say what they like.

`verify.sh` builds one database from the master and one from
`petapp_at_last_release.sql` + `changes/`, and diffs the schema dumps. It
catches the failure that matters: the two paths producing *different* schemas
while both look correct.

> `db/petapp_at_last_release.sql` is **committed** (since release hardening,
> 2026-10-17) so CI can run `verify.sh`. It is the schema the scripts in
> `changes/` start from. Replace it only when retiring scripts every environment
> has run: copy `petapp.sql` over it and remove those scripts, in one commit.
> Never edit it by hand.

### Step 1b — Privacy by design: the map rule, in the same commit

**The checklist** (GDPR_PLAN.md Phase 6). Answer every line for each new
column, table, integration, cookie, browser store, log, job or screen that
touches a person's data, in the pull request. A "don't know" goes to the
owner before it ships, not after.

| # | Question | Where the answer goes | Enforced by |
|---|---|---|---|
| 1 | What is it, and whose (owner, provider, guest, applicant, staff, someone named in text)? | `PersonalDataMap` rule: shape, class, subjects | `PersonalDataCoverageTests` |
| 2 | Why — which purpose (P1–P19), and its legal basis? Is it needed at all, or at this precision? | the rule's purposes; GDPR_PLAN.md B2 | review |
| 3 | How long is it kept, and what deletes it? | the rule's retention; a `RetentionRule` if it is a period | `RetentionTests` (review that the rule exists) |
| 4 | What does an access request return; is it portable? | the rule's export; an `ExportPlan` section | `ExportPlanCoverageTests` |
| 5 | What does account deletion do to it? | the rule's erasure; an `ErasurePlan` step | `ErasurePlanCoverageTests` |
| 6 | Does it leave Leash — a provider, an SDK, a host the browser calls? Which region, which contract? | an external rule in the map; a row in `docs/processors.md` | `PersonalDataCoverageTests`, `WebSecurityPolicyTests` |
| 7 | Can staff see it? Through which screen, and which role? | the service's `StaffGate` role; a staff access record (below) | review; `StaffAccessTests` for the existing screens; `GdprAuthorizationWalkTests` for every GDPR endpoint (a new GDPR route joins its lists) |
| 8 | Does it change what the privacy notice says? | `docs/legal/privacy-notice.md`, then a new version (Admin → Legal) | review |
| 9 | Does it raise the risk enough to revisit the DPIA screening? (new kind of data, a new kind of person, large scale, location, Art. 9 or 10) | `docs/dpia-screening.md` | review |

**A screen that shows staff people's data records the look** (GDPR_PLAN.md
Phase 6, G13). Every admin read that returns identifiable people — a
person's page, a list, a search, a download — calls
`IStaffAccessLog.RecordAsync` once, after the role check passed and before
it answers: who, which screen (a `StaffAccessKinds` value with a label),
every account it showed, the record opened, and the filters used. Filters
are enum values and ids only: a search box or an IP filter goes through
`StaffAccessLog.Typed`, which keeps that it was used, never what was typed.
A refused or not-found read records nothing. The records are append-only in
the database (`014_staff_access.sql`), admin-only to read, and kept 6 years
(B6). The overview's counts and charts show nobody and are not recorded.

**Every new column, integration, cookie, browser store, web package or
feature that holds personal data adds its rule to `PersonalDataMap`
(`Leash.Core/Privacy/`) in the same commit** (GDPR_PLAN.md Part E; STATUS
§3-GDPR). Export, erasure, retention and the records-of-processing document
read the map; a location it does not know about is one that a deletion would
miss and an access request would leave out.

- **A column**: a `.C("column", Shape…)` line in its table, in schema order —
  class, shape, and any export, erasure, retention or purpose that differs
  from the table's. Prose is `S.FreeText`, a document `S.Json`. A hash or
  token is `S.Secret` and never exported.
- **A new table**: a `new TableRules(…)` with its record kind, owner,
  purposes (`Purposes.P…`), subjects, export, erasure and retention.
- **Something outside PostgreSQL** — a provider, an SDK, a config section, a
  cookie, a `localStorage` key, a log or file store: an entry in
  `PersonalDataMap.External` whose `Triggers` name what the code uses
  (`config:Email:ResendApiKey`, `host:api.resend.com`, `cookie:leash.session`,
  `storage:leash-cart`, `package:@stripe/stripe-js`). A web package that
  sends nothing goes in `WebPackagesThatSendNothing` — after checking.
- Then regenerate the document: from `API/`,
  `UPDATE_PRIVACY_DOCS=1 dotnet test --filter PersonalData`, and commit
  `docs/personal-data.md`.

For each, answer the plan's checklist: purpose and legal basis, retention,
what an access and a portability request return, what erasure does, and
which processor holds it. `PersonalDataCoverageTests` enforces what a test
can see — an unmapped column or integration fails the build, naming it; the
rest is review.

**No page loads anything from another host** (GDPR_PLAN.md Phase 1). Every
script, style, font and image comes from the frontend's own origin, so no
third party learns who views a page. Stripe's card step is the only
exception. In practice:

- A font is an npm package bundled by Vite (`web/src/fonts.ts`), never a
  CDN `<link>`. A picture is a file under `web/public/` (`/photos/…`,
  `/products/…`), never a remote URL.
- A picture a **user** chooses (`photoUrl`, `avatarUrl`) must pass
  `OwnImages.IsAllowed`. A new image field gets the same validator rule.
- A third-party SDK loads only on the screen that needs it (see
  `@stripe/stripe-js/pure` in `PaymentForm.tsx`).
- The Content-Security-Policy in `web/public/web.config` refuses any other
  host. Widening it is a privacy decision: it needs an external-location
  rule in the map and a change to `WebSecurityPolicyTests`.

**A new place that holds a person's data needs an erasure step** (GDPR_PLAN.md
Phase 3). If its map rule says erasure deletes, scrubs, blanks or
pseudonymizes it, `ErasurePlanCoverageTests` fails until one of the steps in
`Privacy/ErasurePlan.cs` lists it under `Covers`. Either an existing step's
SQL in `ErasureRepository` already reaches it, or a new step is added:

- Name the step in `ErasurePlan` (in dependency order) and give it its SQL
  in `ErasureRepository.Sql`.
- The predicate **only matches rows that still hold the data**
  (`WHERE body <> 'Message deleted'`). That is what makes a re-run and
  verification work; there is no progress key.
- A deletion that would cascade into another person's records (a vet visit,
  a booking) is a scrub instead.
- **The predicate must be served by an index on the person's column**
  (`"ownerId"`, `"fromUserId"`, …). The job runs it once per batch and the
  export once per section; without the index each run reads the whole table
  — on the Phase 7 load database, 2 million message rows to erase a person
  with 90 messages (`015`). Check it with `EXPLAIN (ANALYZE)` on a prepared
  statement, since the app binds parameters.
- **"This person's caretaker, vet or shelter profile"** is
  `= (SELECT id … WHERE "userId" = @userId)`, not `IN (…)`: each person has
  at most one, and inside an `OR` the `IN` form makes Postgres read the whole
  table.
- A step on a **partitioned** table (its `Key` includes the partition column)
  gets its batch as an id array first (`RunBatchAsync`); keep it that way, or
  each batch reads every partition.

Two more rules:

- **An account that is being deleted is gone.** A new public read or a new
  "book this person" path checks `AccountStatus.IsGone`, as the profiles,
  search and bookings do.
- **An activity line that quotes typed words** (`ActivityText.Literal`) needs
  its wording without them in `ErasureRepository.LiteralFreeSummaries`; a
  test reads the source and fails otherwise.

**…and a place in the copy of their data** (GDPR_PLAN.md Phase 4). If its
map rule exports it (`Access` or `AccessAndPortability`),
`ExportPlanCoverageTests` fails until a section of `Privacy/ExportPlan.cs`
returns it. A new table usually needs a section:

- `Where`: which rows are the person's, over the alias `t` with `@userId`.
  One section per capacity (the bookings they made, the bookings they took).
- `Provided`: whether the person wrote these rows. Only provided sections go
  in the portable file.
- `Only`: for rows someone else wrote about the person, the columns that are
  the person's to see. The other party's words, contact details and
  addresses stay out (Art. 15(4)).

The files are built at download from one snapshot and never stored.

**…and a retention period** (GDPR_PLAN.md Phase 5). The map's retention text
says how long it is kept; if that is a period, the retention job
(`Services/PrivacyRetention.cs`) enforces it:

- Add a `RetentionRule` to `Privacy/RetentionRules.cs` (a name, what it does
  in plain words, the period, the decision that set it) and to `All`.
- Give it its SQL in `RetentionRepository`, deleting or blanking in batches
  (`LIMIT @batch`) and matching **only rows past the cut-off that still hold
  the data**, so a rerun changes nothing. The period is a clamped
  `Privacy:Retention:*` setting.
- Accounts are never deleted by a rule: a rule that ends an account hands
  it to the erasure job (`IErasureService.EraseBySystemAsync`).
- Test it on both sides of the cut-off in `RetentionTests`, with a rerun.

### Step 2 — Entity and DTOs

`Leash.Core/Models/Entities/<Name>Entity.cs` — a **mutable class with a
parameterless constructor**, one property per column, plus `ToDto()`.

```csharp
public class PetEntity
{
    public string Id { get; set; } = "";
    public string OwnerId { get; set; } = "";
    public DateTimeOffset OwnedSince { get; set; }
    public string[] Allergies { get; set; } = [];

    public PetDto ToDto() => new(Id, OwnerId, /* … */);
}
```

**Not a positional record.** Dapper matches a constructor by comparing the
reader's reported field types, and it fails on the two types this schema leans
on: `text[]` is reported as `System.Array` (not `string[]`) and `timestamptz` as
`DateTime` (not `DateTimeOffset`). The failure is a runtime
`InvalidOperationException` naming the signature it wanted. Mutable properties
sidestep it entirely — see `Persistence/DapperSetup.cs`.

DTOs in `Leash.Core/Models/Dtos/` **are** positional records — nothing
materialises them from a reader.

Where the same table needs two projections (a public one and a privileged one),
write two types and let the narrower one be the default. `UserEntity` /
`UserCredentialEntity` is the pattern: the password hash exists only on the
subclass, and only two queries ask for it.

### Step 3 — Repository interface, then implementation

`Leash.Core/Repositories/Interfaces/I<Name>Repository.cs`. One interface per
aggregate, exposing only the operations actually needed. **No generic
`IRepository<T>`** — with Dapper there is no change tracker to abstract over,
and a uniform CRUD surface flattens projections that are deliberately different.

Every method takes an optional transaction scope, last-but-one:

```csharp
Task<PetEntity?> GetByIdAsync(
    string id, ITransactionScope? scope = null, CancellationToken ct = default);
```

The implementation opens a `DbSession`, which borrows the caller's connection
when a scope is passed and takes one from the pool when it is not:

```csharp
public async Task<PetEntity?> GetByIdAsync(
    string id, ITransactionScope? scope = null, CancellationToken ct = default)
{
    await using var session = await DbSession.OpenAsync(db, scope, ct);
    return await session.Connection.QuerySingleOrDefaultAsync<PetEntity>(
        new CommandDefinition(
            $"SELECT {Columns} FROM pets WHERE id = @id",
            new { id }, session.Transaction, cancellationToken: ct));
}
```

Two rules for the SQL:

- **Spell out the columns.** A `const string Columns` with explicit
  `AS "PascalCase"` aliases, never `SELECT *`. The tables hold password hashes,
  provider ids and session watermarks; a `SELECT *` into an entity that happens
  not to bind them today is one added property away from serialising a secret.
- **Quote camelCase identifiers.** The schema came from Prisma, so columns are
  `"ownerId"`, `"createdAt"`, `"stockQty"`. Unquoted, PostgreSQL folds them to
  lowercase and the query fails to find them.

### Step 4 — Service interface, then implementation

`Leash.Core/Services/Interfaces/I<Name>Service.cs`. This is where the rules go,
and where the reasoning goes in a docstring — a future reader needs to know *why*
a branch exists, not just that it does.

Return shapes the controller can map without knowing the domain:

- `null` for "not found" / "refused, no detail needed"
- an `enum` failure alongside the value for "refused, and the reason changes the
  status code"
- a tuple `(T? Value, TFailure? Failure)` when both are needed

Never return an `IActionResult` from a service.

### Step 5 — Transactions

**Rule: a write touching more than one row or more than one table runs in a
transaction.** The service owns it:

```csharp
await using var scope = await unitOfWork.BeginAsync(ct);

var pet = await pets.GetByIdAsync(petId, scope, ct);
if (pet is null) return null;                    // disposes → rolls back

await pets.UpdateOwnerAsync(petId, newOwnerId, scope, ct);
await records.ReparentAsync(petId, newOwnerId, scope, ct);

await scope.CommitAsync(ct);
```

Disposing without committing rolls back, so an early `return` or a thrown
exception leaves nothing behind. Keep expensive CPU work (bcrypt, image
processing) **outside** the scope so it does not hold a row lock.

When another service's write must land in your transaction — a guest booking
writes the user and the pet, then the booking — do not copy that service's
rules. Give it a `…InAsync(…, ITransactionScope scope)` method that runs every
rule inside the caller's scope without committing, and make its ordinary method
a wrapper that begins, calls it, and commits on success
(`IBookingService.CreateInAsync`, `IAppointmentService.CreateInAsync`).

Use `SELECT … FOR UPDATE` when a decision is read and then written, and two
callers racing must not both succeed — stock decrements, token rotation, claiming
a unique value.

**Every successful state change records activity, in the same transaction**
(STATUS §3-MON, Phase 3), beside the notice and the audit row:

```csharp
await activity.RecordAsync(new ActivityEntry(
    ActivityActions.BookingAccepted, ActivityActor.Caretaker(callerId), "booking", booking.Id,
    "{actor} accepted {subject}'s booking", booking.OwnerId, new { from, to }), scope, ct);
```

The action is a constant in `Models/Enums/ActivityActions.cs` (add new ones
there). The summary is a template whose names are filled in at read time, so it
never holds a name, email, phone number, message, review or health detail;
user-supplied words go through `ActivityText.Literal`. The subject is the other
party. Failed attempts are not recorded. A staff action records through
`IAuditLog`, which writes the `admin.*` activity row itself. A new mutating
endpoint goes into `ActivityCoverageTests` (recorded, or an exception with its
reason), or that test fails.

### Step 6 — Controller

```csharp
[ApiController]
[Route("api/v1")]
public sealed class PetsController(IPetService pets) : ControllerBase
{
    [HttpGet("pets/{id}")]
    [Authorize]
    public async Task<IActionResult> Get(string id, CancellationToken ct)
    {
        var pet = await pets.GetForCallerAsync(User.RequireUserId(), id, ct);
        return pet is null ? ApiResults.NotFound($"Pet {id} not found") : Ok(pet);
    }
}
```

- `[Route("api/v1")]` on the class, the resource path on the method. Versioned
  from the first endpoint — an app-store binary cannot be force-updated.
- **`ApiResults`, never `BadRequest(...)` / `NotFound()`.** The framework helpers
  emit `ProblemDetails` (`title`, `status`, `traceId`), which is a different
  shape from the error envelope the frontend parses.
  `SuppressModelStateInvalidFilter` is on for the same reason.
- `[Authorize]` per action. There is **no fallback policy**, so a new action is
  public until it says otherwise — deliberate, because a fallback policy hides a
  missing authorization check behind a 401 that looks correct.
- `User.RequireUserId()` throws rather than returning null. Only use it behind
  `[Authorize]`, where a missing id means the pipeline is misconfigured.
- **An endpoint that starts something new** — a booking, an appointment, an
  order, a membership, an adoption application — carries
  `[RequiresCurrentTerms]` (GDPR_PLAN.md Phase 2): 409 `terms_required`
  until the signed-in person has accepted the terms version in force, and
  the web app opens the update prompt. Never on reads, cancelling,
  messaging or a privacy right. A new way to **create an account** takes a
  `LegalAgreementRequest`, checks it with `ILegalService.ValidateAgreementAsync`
  before anything is written, and records it with `RecordAgreementAsync` in
  the same transaction as the account.

### Step 7 — Validator

`Leash.Core/Validation/<Name>Validators.cs`, a `FluentValidation`
`AbstractValidator<TRequest>`. Registered automatically by
`AddValidatorsFromAssemblyContaining` and run by the global
`ValidationActionFilter` before the action body — so an action never re-checks
its own arguments.

Messages are written for the person filling in the form. Paths are translated to
the JSON contract (`roles[0]`, not `Roles[0]`) by `Http/ValidationIssues.cs`.

Every issue also carries a **code** from `IssueCodes` (VALIDATION_PLAN.md V1),
the thing a client — the mobile app above all — reacts to or translates:

- **Built-in rules need nothing.** `NotEmpty` → `required`, `MaximumLength` →
  `too_long` with `params.max`, `InclusiveBetween` → `out_of_range` with
  `params.min`/`max`, `EmailAddress`/`Matches` → `invalid_format`.
- **An email field uses `.ValidEmail()`** (`Validation/EmailRule.cs`), never
  `EmailAddress()`, which lets `sam@nowhere` through.
- **A `Must(...)` rule names its code**: `.WithErrorCode(IssueCodes.InvalidChoice)`
  for "one of these values", `InvalidFormat`, `OutOfRange`, `Duplicate`; a
  count limit is `TooMany` **with its number as state**:
  `.Must(a => a.Length <= 20).WithErrorCode(IssueCodes.TooMany).WithState(_ => new { max = 20 })`.
  An untagged `Must` answers `invalid`, which is correct but tells a client
  nothing.
- **A rule with no `.WithMessage` gets a plain-English default** without the
  C# name (`Validation/DefaultMessages.cs`): "Use at most 80 characters".
- **A rule on a nullable's `.Value` needs `.OverridePropertyName("X")`**, or
  its path is `x.value`, which no form field is called.
- The rules also land in the OpenAPI document (MicroElements, `Program.cs`), so a
  validator change is a contract change for any generated client.

### Step 7b — Actions, if the record has a lifecycle

A record a person moves through states (bookings, appointments, orders,
adoption applications, and pets for delete) carries `actions`: what the caller
may do next, so no client re-derives the lifecycle from `status`
(VALIDATION_PLAN.md V3). To add one, or a new move to an existing one:

- **Put the rule in one method the write and the action both call.** The
  services have `CheckMove(from, to, actor)` (and `CheckReschedule`), used by
  the status write and by `ActionsFor`. Never copy the transition table into
  the action, or the two drift.
- **A refused action carries the write's code**: `ActionState.No(ConflictCode.X)`
  when the write would 409, `ActionState.NotPermitted` when it would 403.
  Rules about other records (a rival, a listing, live bookings) stay out of
  `actions`: the write refuses those itself.
- **Attach actions on the caller's own reads and on the write's answer**
  (`dto with { Actions = … }`), never for staff reading someone else's record.
  Anything that needs the database per row (already reviewed, a fee's
  payment) is one query per page, not per row.
- Extend the table in `ActionsContractTests`: for every status and side,
  `allowed` must equal "the write succeeds and changes something".

### Step 7c — Check without saving

`X-Leash-Validate-Only: true` on any write answers `204` or the same `400`,
without running the action (`Http/ValidateOnly.cs`, the validation filter).
A create whose database rules a multi-step form needs early marks itself
`[RunsRulesWhenValidating]`, reads `ValidateOnly.IsRequested(Request)`, and
asks its service for a check. Bookings and appointments run the real create
in a transaction that is never committed. Guest checks run only the
provider's rules (`ProviderRulesAsync`), never the account: an account check
would tell anyone whether an email is registered.

---

## 3. The error envelope

One shape, everywhere. `Leash.Api/Http/ApiResults.cs`.

```jsonc
{ "error": "Validation failed",
  "issues": [{ "path": "pet.weightLbs", "message": "Weight must be between 1 and 400 lb",
               "code": "out_of_range", "params": { "min": 1, "max": 400 } }] }

{ "error": "Bookings need at least 24 hours' notice.", "code": "lead_time",
  "leadTimeHours": 24, "earliestAt": "…", "memberEarliestAt": "…", "isMember": false }
```

| Status | Helper | Meaning |
|---|---|---|
| 400 | `BadRequest` / `ValidationFailed` | Understood, not valid |
| 401 | `Unauthorized` | Not signed in, or session no longer valid |
| 403 | `Forbidden` | Signed in, not permitted |
| 404 | `NotFound` | — |
| 409 | `Conflict(code, msg, extra)` | Illegal transition, or no longer satisfiable |
| 429 | `TooManyRequests(msg, limit)` | Rate limited |
| 500 | *(the exception handler)* | An exception escaped: `{ error, requestId }`, recorded in the error log. Never thrown on purpose — answer a refusal with one of the above |
| 502 | `BadGateway(msg, extra)` | Payment provider failed |
| 503 | `Unavailable` | Feature not configured / switched off |

`Conflict` and `BadGateway` merge `extra` in **beside** `error` rather than
nesting it, because that is what the client reads (`quote`, `productId`,
`orderId`).

**Codes** (VALIDATION_PLAN.md V1; `Leash.Core/Validation/ErrorCodes.cs`):

- Every **issue** has a `code` from `IssueCodes` and, where the rule has
  numbers, `params`. See Step 7 for how a validator sets them.
- Every **409** has a `code` from `ConflictCode`, a closed set. `Conflict`
  takes one as its first argument, so a refusal can't be written without one.
  A new refusal adds a member there and never puts `code =` in `extra`
  (`ValidationContractTests` fails the build if it does).
- **A value of the wrong JSON type names its field**: `weightLbs: 12.5` is
  `{ path: "weightLbs", code: "invalid_type", message: "Enter a whole number" }`,
  not a bare "Invalid JSON body". That message stays for a body that isn't JSON.
- Both lists are published in `GET /config` (`rules.issueCodes`,
  `rules.conflictCodes`), beside the rule numbers a client needs
  (lead time, the late-cancel window, slots per day).
- A refused **action** (`actions.X.reason.code`, Step 7b) uses the same
  conflict codes, plus `not_permitted` and the `late_cancellation` warning
  (`ActionCodes`, published as `rules.actionCodes`).
- **Never rename or remove a code.** The web reads several by name, and an
  installed app can't be force-updated. Add new ones instead.

Drift here presents as unrelated UI bugs across every form in the app. Do not
add a second error shape.

---

## 4. Authentication

Two credentials, one set of endpoints, selected per request by
`AuthSetup`'s policy scheme on the presence of an `Authorization: Bearer`
header.

| | Web | Native |
|---|---|---|
| Credential | HttpOnly cookie, 30 days | JWT access 15 min + rotating refresh 30 days |
| Asked for by | (default) | `X-Leash-Client: mobile` on login |
| Revocation | `sessionsValidFrom` watermark | watermark + `refresh_tokens.revokedAt` |

**Exactly one is issued per sign-in.** Never both — an access token in a response
the browser can read is what the HttpOnly cookie exists to prevent.

### Session revocation — the load-bearing part

Both credentials are self-contained, so there is no session row to delete.
`ISessionValidator` runs on **every** authenticated request (cookie:
`OnValidatePrincipal`; bearer: `OnTokenValidated`) and checks two things:

1. `status == 'active'` — a suspended or deleted account is refused with **401,
   not 403**, because the right client response is to sign out, not retry.
2. the credential's issue time is **at or after** `sessionsValidFrom`.

The watermark is bumped on password reset, on suspension, and by an admin forcing
sign-out — and **deliberately not on ordinary logout**, which would sign every
other device out too. Consequence, pinned by a test: a cookie copied before
sign-out keeps working. See `BUILD_PLAN.md` §11.

When you add an admin action that suspends or force-signs-out a user, bump
`sessionsValidFrom` **and** revoke refresh tokens, in one transaction.

---

## 5. Data conventions

| PostgreSQL | C# | Note |
|---|---|---|
| `text` | `string` | Enum-like values are `text`, validated at the boundary — no PG `ENUM` |
| `text[]` | `string[]` | Native in Npgsql |
| `jsonb` | POCO or `string` | `EnableDynamicJson()` is on |
| integer cents | `int` | **All money.** Never `double`/`decimal` in storage |
| `timestamptz` | `DateTimeOffset` | Via the Dapper type handler |
| `date` | `DateOnly`/`DateTimeOffset` | Calendar-only: `pets.dob`, availability days |

- **Timestamps serialise as `yyyy-MM-ddTHH:mm:ss.fffZ`** — exactly JavaScript's
  `toISOString()`. The frontend does string comparisons on these. `IsoDateTimeConverter`
  handles it; do not add another converter.
- **`Ids.Now()` is the only clock read.** It truncates to milliseconds so the
  value that goes out over HTTP, the value stored in `timestamptz` and the value
  read back all agree.
- **`Ids.New("prefix")`** for new ids. Prefixes match the seed data (`u`, `p`,
  `b`, `o`). PostgreSQL 18 has `uuidv7()` but the fixtures carry string ids, so
  it is not adopted.
- **Money at the DTO boundary:** the API emits USD decimals where the existing
  contract does (`Booking.priceTotal`, `VetAppointment.fee`) and integer cents
  everywhere else. Divide by 100 in exactly one place.

---

## 6. The web app

```
web/src/
├── api/          one file per domain. NOTHING else calls fetch.
├── auth/         session.ts (login/logout/refresh), demo.ts
├── store/        Zustand. session.ts is a *cache*, not the source of truth.
├── components/   ui/ = design system; the rest are app components
├── pages/        one default-export component per route
├── routes.tsx    the route tree
├── App.tsx       the shell (header, banners, footer, toaster, SessionSync)
├── lib/          utils, motion, photos — framework-agnostic
└── types/        copied verbatim from the reference project
```

- **The API is a separate origin** (since 2026-10-17, `deploy/README.md`).
  `web/public/config.js` sets `apiBaseUrl` — `:5001` in development, the IIS
  backend site when deployed — and `api/_client.ts` prefixes every call with
  it and sends `credentials: "include"`. The API allows the SPA in
  `Cors:Origins`. There is no Vite proxy. A new endpoint needs nothing extra
  to work cross-origin; a new *header* the client sends would need to be
  allowed (the policy allows any header today). **On the Linux host they are
  one origin again** (`deploy/linux/nginx-leash.conf`): nginx serves the SPA
  and passes `/api` to the API, `config.js` there says `apiBaseUrl: ""`, and
  `Cors:Origins` is unset. The client code is the same in both layouts. The
  CSP lives in both `web/public/web.config` and the nginx site;
  `WebSecurityPolicyTests` checks both.
- **`@/` resolves to `src/`** — declared in *both* `vite.config.ts` and
  `tsconfig.app.json`. Both are needed (`tsc -b` runs first in `npm run build`).
- **Pages call `src/api/*`, never `fetch`.** That rule is what kept the reference
  frontend portable enough to move here.
- **Navigation lives in `lib/nav.ts`.** The header is for the public pages
  (Find care, Vets, Adopt, Store) and the way in. Every page a signed-in person
  works in — dashboard, account, orders, the admin console — sits beside the
  sidebar (`components/app/AppSidebar.tsx`), which `App.tsx` mounts for the
  paths `hasSidebar` names. A new such page: add its path there, and a menu
  item in the right group (for staff, with the role the API checks). Pages do
  not draw their own section menus.
- **Signed-in pages fill the window.** The sidebar is docked to the left edge
  and collapses to an icon rail (kept in `localStorage`). A page is still
  written with its own centred `max-w-*` root; beside the sidebar,
  `.app-page > div > *` in `index.css` lifts that cap so the page uses the full
  width. It touches only the page's root element — give inner blocks their own
  widths where a line would get too long.
- **Rules are the server's; the web only places its answers** (VALIDATION_PLAN.md
  V6). A new form:
  - zod checks only that required fields are filled;
  - the `catch` calls `applyServerIssues` (react-hook-form) or
    `serverProblems` (`lib/serverErrors.ts`), with a map for any server path
    that isn't a field name;
  - a step that moves on before saving sends the body with `check*`
    (`X-Leash-Validate-Only`);
  - booking-like refusals go through `requestProblems`;
  - a limit shown in the UI comes from `usePublicRules` (`/config`).

  A button for a lifecycle move shows on `can(record.actions?.x)`
  (`lib/actions.ts`), never on `status`. A late cancel asks via
  `confirmCancel`. **Never copy a server rule into `lib/`.** `lib/pricing.ts`
  is an estimate only, and `lib/delivery.ts` is help-page copy.
- **Guards are UX, not security.** `RequireAuth` waits for `hasHydrated` before
  deciding, so a signed-in user reloading a guarded page sees a skeleton rather
  than a redirect. Every endpoint re-checks server-side.

### Porting a screen from the reference project

| From | To |
|---|---|
| `next/link` `<Link href>` | `react-router` `<Link to>` |
| `next/navigation` `useRouter()` | `useNavigate()` |
| `useSearchParams()` | `useSearchParams()` (react-router) |
| `usePathname()` | `useLocation().pathname` |
| `useParams()` | `useParams()` (react-router) |
| `next/image` | `components/Avatar.tsx`, or a plain `<img>` with width/height |
| `"use client"` | delete it |
| `app/x/page.tsx` | `pages/XPage.tsx` + an entry in `routes.tsx` |
| `next/image fill` in a sized box | an `absolute inset-0 h-full w-full object-cover` `<img>`, with `BLUR_DATA_URL` as the box's CSS background |
| a file under the reference's `public/` | the same path under `web/public/` |
| `lib/api/*` | `web/src/api/*` — cursor pages (`{ items, nextCursor }`), nested `{ profile, user }`, self-only lists with no user id |
| a client copy of a server rule (Rx active, allergen match) | ask the server — the quote answers both |
| a renamed or removed route | a `<Moved to=…>` entry in `routes.tsx`, so old links redirect |

**Port the reference screen first, adapt it to the API second.** A screen that
looks different from the reference is an unfinished port unless the difference
is a REQUIREMENTS.md §12 fix — and then it is listed in `STATUS.md`.

---

## 7. Testing

```bash
cd API && dotnet test          # 1643 tests, ~25m
cd web && npm run build        # tsc -b && vite build
cd web && npx oxlint src
./db/verify.sh                 # must print ✓ IDENTICAL
```

Two levels, and both matter:

- **Service tests** resolve from a real DI container (`CoreHost`) and exercise
  `Leash.Core` directly. This is the level the reference project's 28 Vitest
  suites work at, and **those suites are the specification** — port them as you
  go, not at the end. They encode the transition tables, the actor rules and the
  money rules.
- **Endpoint tests** boot the app (`LeashApp`) and speak HTTP. They cover what
  service tests structurally cannot: that the cookie is issued, that
  `[Authorize]` is actually on the action, that a 401 carries the envelope. An
  authorization hole lives in exactly that gap.

`DatabaseFixture` rebuilds `petapp_test` from `db/petapp.sql` on every run, then
Respawn-truncates and re-seeds before each test. Rebuilding is deliberate: the
suite is also the check that the master schema produces a working database.

> **Trap:** `WebApplicationFactory.ConfigureAppConfiguration` is applied *after*
> `Program`'s body has already read the connection string, so it cannot redirect
> the data source. `LeashApp` sets **environment variables** instead
> (`ConnectionStrings__Default`), which `WebApplicationBuilder` reads early
> enough. Getting this wrong makes the tests silently run against `petapp_dev`
> and pass anyway.

Put tests in one `[Collection(DatabaseCollection.Name)]` so xUnit serialises
them — they share one database and each resets it.

---

## 8. Configuration

Read from `appsettings.Development.json` locally, environment variables in
production (double underscore for nesting: `ConnectionStrings__Default`).

| Key | Purpose |
|---|---|
| `ConnectionStrings:Default` | PostgreSQL |
| `Auth:Secret` | Signs cookies and access tokens. Rotating it signs everyone out — the break-glass action |
| `Auth:Google:ClientId` / `:ClientSecret` | Both set ⇒ Google button appears; unset ⇒ 503 |
| `App:Origin` | Where emailed links point. **Configuration, never the `Host` header** — otherwise `Host: attacker.example` yields a valid reset link on an attacker's domain |
| `Email:ResendApiKey` | Unset ⇒ the mailer logs instead of sending |
| `Email:DevMode` | Returns action links in responses. **Forced off outside Development**, whatever it says |
| `Email:From` | Sender for Resend. Default `Leash <onboarding@resend.dev>` |
| `Cors:Origins` | The SPA's address(es) when it is a separate site. Unset ⇒ nothing cross-origin |
| `Fulfilment:Enabled` / `:IntervalMinutes` | The order fulfilment job. **One instance only** |
| `Notifications:Outbox:Enabled` / `:IntervalSeconds` | The notification email drain (default on, 15 s). Safe on every instance |
| `Payments:Provider` | `demo` (default) or `stripe`. **`stripe` without `Payments:Stripe:SecretKey` refuses to start**; an unknown value refuses to start |
| `Payments:Stripe:SecretKey` | Stripe secret key. Environment variable only |
| `Payments:Stripe:WebhookSecret` | The webhook endpoint's signing secret. **Unset ⇒ every webhook is a 403** |
| `Telemetry:Requests:Enabled` / `:WriterEnabled` / `:QueueCapacity` | The request log (STATUS §3-MON): the middleware and its writer (default on), only the writer (the tests turn it off and flush by hand), and how many records may wait before new ones are dropped (10,000). Safe on every instance |
| `Telemetry:Errors:Enabled` / `:WriterEnabled` / `:QueueCapacity` | The error log (STATUS §3-MON): capturing logged errors and its writer (default on; the exception handler's 500 answer does not depend on it), only the writer (off in the tests), and the queue (2,000) |
| `Network:TrustedProxies` | Addresses or CIDR networks of proxies allowed to say who the client was (`X-Forwarded-For`) and whether it used https (`X-Forwarded-Proto`, which makes the `SameAsRequest` cookies `Secure` behind nginx). Loopback is always trusted. The host header is never taken from a proxy. **A value that does not parse refuses to start.** `Http/NetworkSetup.cs` |
| `Telemetry:Maintenance:Enabled` / `:IntervalMinutes` | The monitoring tables' partition and retention job (default on, 360). Safe on every instance |
| `Telemetry:Retention:ApiRequestDays` / `:ErrorDays` / `:HourlyStatsMonths` | 30 / 90 / 13 (owner, 2026-11-28). Activity is never trimmed |
| `Legal:MinimumAge` / `:MinimumAgeByCountry:{CC}` | The age a person confirms at signup and guest booking (18, D16; never below 13). Per country when the app knows it (not yet). GDPR_PLAN.md Phase 2 |
| `Legal:Language` | The language whose legal documents are presented and accepted (`en`) |
| `Legal:Consents:MarketingEmail` / `:OptionalCookies` | Whether those consents are offered (both false: D13, no optional cookies). Withdrawing works either way |

Anything damaging if published goes in an environment variable, not in a file.

---

## 9. Things that will bite you

1. **Positional records + Dapper** → runtime materialisation error. Entities are
   mutable classes. (§2 step 2)
2. **`SELECT *`** → a secret in a response, eventually.
3. **Unquoted camelCase columns** → "column ownerid does not exist".
4. **`BadRequest(...)` in a controller** → `ProblemDetails` instead of the
   envelope, and a client that cannot parse the error.
5. **`WebApplicationFactory` config** → tests against the wrong database. (§7)
6. **Forgetting `./db/verify.sh`** → master and change scripts diverge silently.
7. **A read-then-write without a transaction** → a race that only shows up in
   production.
8. **Bumping `sessionsValidFrom` on logout** → signs every device out. Don't.
9. **A Dapper multi-map segment whose every column is NULL materialises as
   `null`**, not as an empty object — so the mapper lambda must construct its
   result rather than mutate the argument. `VetRepository.SearchAsync` splits on
   a `DistanceMiles` that is `NULL::float8` when no origin was given, and got
   thirteen `NullReferenceException`s before this was understood.
10. **Positional-record equality is memberwise and arrays compare by
    reference** → two structurally identical DTOs are never `Assert.Equal`.
    Compare serialised JSON in tests.
11. **Ids are random, so they are not an order.** `Ids.New` makes UUIDs. Rows
    written in one batch with one timestamp sort randomly by id — an order
    timeline read "shipped, delivered, out for delivery" before
    `OrderLifecycle.Timeline` added a lifecycle tie-break. The reference used
    time-ordered cuids and never saw it; anything ported that sorts by id as a
    stand-in for creation order has the same latent bug.
12. **FluentValidation runs every rule in a chain even after one fails.** A
    `.Must(x => x.Length …)` after `.NotNull()` gets the null. Use
    `.Cascade(CascadeMode.Stop)`.
13. **The monitoring tables are partitioned, and their partitions are not
    schema.** `api_requests` (by UTC day) and `activity_events` (by UTC
    month) get their partitions from the telemetry maintenance job at run
    time; the schema has only each table's `_default` partition. So: never
    regenerate `petapp.sql` from `petapp_dev` (§2 step 1); never create a
    dated partition in a change script (it would depend on the day it ran);
    a primary key or unique index on them must include `"occurredAt"`; and a
    test that creates partitions should use its own far-off dates, because
    Respawn empties tables between tests but does not drop them.
14. **Read the caller's address with `ClientIp.Of`, never from a header.**
    `X-Forwarded-For`'s first entry is whatever the caller wrote. The
    forwarded-headers middleware resolves the real one through
    `Network:TrustedProxies` into `Connection.RemoteIpAddress`.
15. **Dapper sends a `TimeSpan` parameter as SQL `time`, not `interval`.**
    `date_bin(@step, …)` then fails. Pass seconds and build the interval in
    SQL (`make_interval(secs => @stepSeconds)`), as `MonitoringRepository` does.
16. **Monitoring reads are measured on a load database, not on the seed.**
    Two that looked fine on a few hundred rows failed on the Phase 5 load
    (10M requests; STATUS §3-MON): a CTE whose histogram buckets a
    correlated subquery picked back out, which the planner reran per bucket
    (the 30-day chart over the 5 s timeout), and filters no index served,
    whose capped count then reads the whole window. So: group
    `api_stats_hourly` in one pass, summing each bucket in the `GROUP BY`
    (`SummedHistogram`, with `SummaryMemory`'s transaction-local
    `work_mem`); and give a new log filter an index, or time it on a load
    database first — never drop the time window to make it fast.
17. **A column or integration without a privacy map rule fails the build**
    (`PersonalDataCoverageTests`, §2 step 1b). The message names what is
    missing; add the rule, regenerate `docs/personal-data.md`, commit both
    with the change. A column whose name sounds like prose (`reason`,
    `notes`, `title`) but holds a code needs `structuredBecause:` on its
    rule.
18. **System.Text.Json names the record, not the field, when binding fails.**
    Every request type here binds through its constructor, so a decimal into
    `int WeightLbs` reports "could not be converted to …PetInputRequest". The
    filter therefore reads the field's type from the body type along the JSON
    path (`ValidationIssues.FromBinding`), and doesn't parse the message.
    Query-string type errors (`?limit=abc`) aren't mapped to a field yet.
