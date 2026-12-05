# Deploying to IIS: backend and frontend as two sites

| Site | Port | Folder | What it is |
|---|---|---|---|
| Backend | 8080 | `C:\inetpub\wwwroot\leash` | `dotnet publish` of `API/src/Leash.Api` |
| Frontend | 8081 | `C:\inetpub\wwwroot\leashfrontend` | the contents of `web/dist` after `npm run build` |

Two settings connect them:

1. **The frontend's `config.js`** says where the API is.
2. **The backend's `Cors:Origins`** says which frontend may call it.

## 1. The frontend: `config.js`

`config.js` sits next to `index.html` in the frontend folder. Edit it on the
server. You don't need to rebuild.

```js
window.LEASH_CONFIG = {
  apiBaseUrl: "http://localhost:8080",
};
```

Every API call goes to `apiBaseUrl` + `/api/v1/...`. Development works the
same way: `web/public/config.js` points at `http://localhost:5001`.

## 2. The backend: `appsettings.Production.json`

Create this file in the backend folder, next to `Leash.Api.dll`:

```json
{
  "ConnectionStrings": {
    "Default": "Host=localhost;Port=5432;Database=leash_review;Username=leash;Password=devonly"
  },
  "Auth": {
    "Secret": "<64 random characters: openssl rand -base64 48>"
  },
  "App": {
    "Origin": "http://localhost:8081"
  },
  "Cors": {
    "Origins": [ "http://localhost:8081" ]
  },
  "Email": {
    "Provider": "none"
  },
  "Privacy": {
    "Register": { "Provider": "none" }
  }
}
```

- **`Email:Provider: none`** says out loud that this server sends no email.
  **Without it, or a Resend key, the API refuses to start** outside
  Development (see §4). A server that silently drops every verification and
  reset email, or writes them to a log, is worse than one that will not
  start. **Add it to the review server's file before deploying a build from
  GDPR Phase 1 onwards.**
- **`Privacy:Register:Provider: none`** says out loud that this server
  keeps no deleted-accounts register (GDPR Phase 5), so restoring a backup
  of it could bring an erased account back without anyone noticing. Fine
  for a review server with demo data. **A server with real people needs a
  register instead**: a database of its own (never the main one), named in
  `ConnectionStrings:Register`, e.g.
  `"Register": "Host=localhost;Port=5432;Database=leash_register;Username=leash;Password=…"`,
  backed up separately from the main database. The API creates its one
  table there. **With neither, the API refuses to start** outside
  Development. Add one or the other before deploying a build from GDPR
  Phase 5 onwards. See "Restoring a backup" below.
- **`Cors:Origins`** is the frontend's address, exactly as the browser shows
  it: scheme, host and port, with no trailing slash.
- **`App:Origin`** is also the frontend's address. Links in emails point
  there.
- **`Network:TrustedProxies`** — only if a proxy on *another* machine sits in
  front of IIS (a load balancer, a reverse proxy): its address or subnet,
  e.g. `"Network": { "TrustedProxies": [ "10.0.0.0/8" ] }`. The API takes
  the caller's address from `X-Forwarded-For` only through trusted proxies;
  loopback is always trusted, so IIS alone and a Cloudflare tunnel running on
  this PC need nothing. Leave it out rather than trusting a wide range — a
  trusted proxy can tell the rate limits any address it likes.

Then restart the backend: recycle its app pool, or run `iisreset`.

Swagger is at `http://localhost:8080/swagger`. To turn it off, set
`"Swagger": { "Enabled": false }`.

## 3. Publishing a new build

From an **elevated** PowerShell at the repository root:

```powershell
.\deploy\publish-iis.ps1
```

It builds the SPA, publishes the API, takes the API site offline with
`app_offline.htm` while its files are replaced, and mirrors both folders. It
**keeps** the server's `appsettings.Production.json` and the frontend's
`config.js` — the build only ships the development copy of `config.js`, which
is installed on a first deploy only. `.\deploy\publish-iis.ps1 -StageOnly`
builds into `API\src\Leash.Api\bin\iis-staging` and stops, needing no rights.

Then apply any new `db/changes/NNN_*.sql` (see **Database** below).

## 4. Payments and email

All in `appsettings.Production.json`, or as environment variables
(`Payments__Provider`, …):

| Setting | What it does |
|---|---|
| `Payments:Provider` | `demo` (default — no money moves) or `stripe` |
| `Payments:Stripe:SecretKey` | Required with `stripe`. **The API refuses to start without it** rather than taking pretend payments for real orders |
| `Payments:Stripe:WebhookSecret` | The signing secret of the endpoint registered in Stripe at `https://<api>/api/v1/webhooks/stripe`. **Unset, every webhook is refused (403)** |
| `Email:ResendApiKey`, `Email:From` | Real email through Resend. **Add the sending domain in Resend's EU region (`eu-west-1`, Ireland) first**: the region is chosen in Resend's dashboard when the domain is added, not here (GDPR_PLAN.md U2) |
| `Email:Provider` | `none` to run with no email at all (a review server). With no key and no `none`, **the API refuses to start** outside Development. Without Resend, only each email's recipient and subject are logged, never its text or links |

With Stripe, also set `stripePublishableKey` in the frontend's `config.js`,
and give the Leash Plus plan its Stripe price
(`UPDATE plans SET "stripePriceId" = 'price_…' WHERE key = 'leash_plus'`) —
until then the plan shows as not for sale and checkout answers 503.

## 5. More than one API instance

- **The fulfilment job must run on exactly one.** Set
  `Fulfilment__Enabled=false` on every other instance. Two running it is safe
  (every move is conditional) but does the work twice. The same job retries
  unacknowledged refunds and purges old webhook payloads.
- **The notification email drain is safe on all of them** — it claims rows
  with `FOR UPDATE SKIP LOCKED`. Turn it off with
  `Notifications__Outbox__Enabled=false` if you want it on one.
- **Webhooks are safe on all of them** — each event is claimed once.
- **The telemetry maintenance job is safe on all of them** — it creates the
  monitoring tables' partitions and applies their retention under an advisory
  lock, so one instance does each run and the others skip it.
- **The erasure worker is safe on all of them** — it claims account
  deletions with `FOR UPDATE SKIP LOCKED` under a 10-minute lease that every
  batch renews, so a deletion interrupted by a restart is finished by
  whichever instance looks next. `Erasure__Worker__Enabled=false` turns it
  off on an instance; `Erasure__Worker__IntervalSeconds` (default 60) sets
  how often it looks. Keep it on somewhere: deletions with a 7-day window
  are carried out by this worker.

## Making it public with Cloudflare Tunnel

The client's browser has to reach **both** sites, so start one tunnel for
each port:

```powershell
cloudflared tunnel --url http://localhost:8080   # prints https://aaa.trycloudflare.com (API)
cloudflared tunnel --url http://localhost:8081   # prints https://bbb.trycloudflare.com (frontend)
```

Then:

1. Set `apiBaseUrl` in the frontend's `config.js` to the API's tunnel
   address.
2. In the backend settings, set `Cors:Origins` and `App:Origin` to the
   frontend's tunnel address.
3. In the backend settings, add `"CrossSiteCookie": true` inside `"Auth"`.
   The two tunnel addresses are different domains, so the login cookie needs
   it.
4. Restart the backend.

**Limits of quick tunnels:**
- Their addresses change on every restart, so repeat these steps each time.
- Safari, which covers every iPhone browser, blocks cross-domain login
  cookies. Logging in fails there.

The fix for both is a domain of your own with permanent tunnels on
`app.yourdomain.com` and `api.yourdomain.com`. They count as one site, so
`CrossSiteCookie` isn't needed and Safari works.

## Database

`load-db.sh` loads the schema, catalogue and demo accounts into an empty
database. The `leash_review` database is already loaded on this PC.

```bash
export PATH="/c/Program Files/PostgreSQL/18/bin:$PATH"
createdb -U leash -h localhost leash_review
./deploy/load-db.sh "postgresql://leash:devonly@localhost/leash_review"
```

Database changes are not applied automatically. When a new
`db/changes/NNN_*.sql` arrives, run it once with `psql`. Check what a database
already has with `SELECT script FROM schema_version;` — each script refuses
to run twice. `leash_review` is at `008_monitoring_filter_indexes` (2026-11-28).

**`009_own_images`** (GDPR Phase 1) changes data, not the schema: it points
every avatar and pet photo at one of the frontend's own `/photos/` files
instead of Unsplash or any other site. Run it with `PGCLIENTENCODING=UTF8`
set. Deploy the frontend from the same build, since the photos ship in it.

**`010_erasure`** (GDPR Phase 3) adds `erasure_jobs` and `erasure_steps` and
rewrites existing audit summaries so they name accounts by id instead of
email. Run it before the API from the same build starts: the API's account
deletion and its erasure worker need the tables. Deploy the frontend from the
same build too (the delete-account and cancel pages). Quick at today's size.

**`011_privacy_requests`** (GDPR Phase 4) adds the `privacy_requests`
register and three columns on `users` (`pendingEmail`, `restrictedAt`,
`objectedTo`). Run it before the API from the same build starts, and deploy
the frontend from the same build ("Your data", the confirm-email page, the
Privacy tab). Then give whoever answers privacy requests the `privacy` staff
role. Quick at any size: the `users` columns are nullable or have a constant
default.

**`012_retention`** (GDPR Phase 5) adds `retention_runs`, the
`users."inactivityWarnedAt"` column and four indexes (notifications,
refresh and verification tokens, webhook events), and rounds stored owner
coordinates to two decimals. Run it before the API from the same build
starts: its retention job writes `retention_runs` a minute after start.
Deploy the frontend from the same build (the Retention tab). The indexes
are quick at today's size; on a large database build them `CONCURRENTLY`
first, as below. The job then runs every 6 hours
(`Privacy:Retention:IntervalMinutes`; `Privacy:Retention:Enabled: false`
turns it off). Its first run on an old database deletes everything past its
period at once — the activity log older than 24 months included — in
batches of 5,000, so expect it to take a while there.

**`013_legal`** (GDPR Phase 2) adds `legal_documents` (with a trigger that
refuses to change or delete a published version), `terms_acceptances`,
`notice_acknowledgements` and `consents`. Quick at any size: new tables
only. Run it before the API from the same build starts, and deploy the
frontend from the same build (the signup and guest-booking boxes, the
update prompt, `/legal/*`, Admin → Legal). A database built fresh with
`load-db.sh` also gets `db/devseed/D002_legal_documents.sql`: version 1 of
each document, published as pending legal review and accepted by every
demo account. **An existing database has no documents** until an admin
publishes them; until then signup asks only for the age box, and nobody is
held by the terms gate.

**Publishing the legal documents (admin workflow).** Admin → Legal, as a
staff member with the `admin` role (`privacy` staff can read, not publish):

1. **New draft** (blank) or **From repository text** (`docs/legal/`).
   Edit the title, the text (Markdown, with Preview) and "What changed";
   **Save**. A draft is never shown outside the console and can be deleted.
2. **Publish**: choose the legal review — **Pending legal review** (shown
   to everyone with "DRAFT — PENDING LEGAL REVIEW") or **Approved by a
   lawyer**, which needs a reference to the approval (who, and where it is
   recorded). There is no default. Untick **Material change** only for a
   correction, and say what changed; leave **In effect from** empty for
   now, or schedule it. Tick that a published version cannot change.
3. Published: the version number is assigned; it is audited
   (`legal.publish`). A material terms version is asked of everyone once,
   and holds new bookings and orders until accepted; a material notice is
   shown once. The **still owed** counts and **Who?** list show who has not
   answered. A mistake is fixed by publishing a new version — never in the
   database (the trigger refuses).

Settings (`appsettings.Production.json`, all optional): `Legal:MinimumAge`
(18), `Legal:MinimumAgeByCountry:{CC}`, `Legal:Language` (`en`),
`Legal:Consents:MarketingEmail` and `Legal:Consents:OptionalCookies`
(false — keep them off until the lawyer and the client say otherwise).

`007` and `008` only add indexes and are quick at today's size. On a large
database, build each index by hand first so writes carry on, then run the
script: it skips an index that already exists. Each script's header has the
exact indexes.

- **A plain table** (`007`'s `bookings`, `vet_appointments`, `payments`;
  `008`'s `api_stats_hourly`): `CREATE INDEX CONCURRENTLY` under the same
  name, outside a transaction.
- **A partitioned table** (`008`'s other four, on `api_requests` and `activity_events`):
  `CONCURRENTLY` is not allowed on the parent, so create the parent's index
  `ON ONLY` (it waits, invalid), build each partition's with `CREATE INDEX
  CONCURRENTLY`, then `ALTER INDEX <parent index> ATTACH PARTITION <partition
  index>` for each; the parent's turns valid when the last is attached.
  Partitions the telemetry job makes later get the index by themselves.

What `008` costs: on the load test (10M requests over 30 days) its three
`api_requests` indexes took 10–19 MB per day's partition each, ~1.2 GB in
all at that volume, and they go when a day is dropped. The monitoring reads
need nothing from the server's PostgreSQL settings: the two that group the
hourly summaries raise `work_mem` to 32 MB inside their own transaction.

## Restoring a backup

A backup taken before someone's account was erased still holds them.
Restoring it must not bring them back (GDPR_PLAN.md Phase 5). The
deleted-accounts register (`ConnectionStrings:Register`) lists every erased
account by id, in a database that is **not** restored with the main one.

1. Restore the main database only. **Never restore the register** to an
   older point: it is what remembers the erasures since the backup.
2. Start the API. If the backup holds anyone erased since, it **refuses to
   start**, saying how many and what to run. Nothing is served meanwhile.
3. In the backend folder, with the same configuration:

   ```bash
   dotnet Leash.Api.dll --reconcile-restore
   ```

   It erases each of them again through the normal erasure job (no email
   is sent), prints how many it found and replayed, and exits with 0 —
   or 1 if any are still back; run it again then.
4. Start the API. Admin → Retention no longer shows the "erased accounts
   are back" alert.

The register keeps each id for the backup window (35 days, D14) plus 30
days, so **don't restore a backup older than 35 days** unless the
register's entries reach back that far. The staging drill is these steps on
the real backup system, once the host is chosen (U1); `RestoreDrillTests`
runs them against a local server on every test run.

**Never forward port 5432 on your router.** PostgreSQL accepts connections
from any address with the dev password.

## Demo accounts

All use the password `leashdemo123`:

- `maya.chen@example.com` (owner)
- `liam.novak@example.com` (caretaker)
- `naomi.ruiz@example.com` (vet)

No email is sent (`Email:Provider: none`): only each email's recipient and subject are logged, never its text or links.
