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

## 6. EU hosting checklist — before any real person's data

The review server on this PC is for demo data only. Before Leash holds a
real person's data, every line below is true on the production host, and
the host's row in `docs/processors.md` is filled in (GDPR_PLAN.md Phase 6,
U1). Tick each with the date and who checked.

**Where the data is**
- [ ] The database, the deleted-accounts register database, backups and
      point-in-time logs, server logs and the API are all in the EU/EEA —
      the provider's region and data-centre country recorded in
      `docs/processors.md`.
- [ ] Backups: encrypted, kept 35 days (D14), in the EU/EEA; the restore
      drill ("Restoring a backup", below) done once on the real backup
      system and its date recorded.
- [ ] The provider's DPA accepted and filed; its subprocessor list checked
      and subscribed to.
- [ ] The Resend sending domain added in `eu-west-1` (U2), if email is on.

**The connection**
- [ ] HTTPS only, on a domain of your own. No quick tunnels
      (`trycloudflare.com`) — they have no DPA (`docs/processors.md` row 5).
- [ ] HSTS on both sites (`Strict-Transport-Security: max-age=31536000`),
      set in IIS or the proxy once HTTPS works everywhere. Not before: a
      browser that has seen it refuses plain HTTP for a year.
- [ ] `Auth:CrossSiteCookie` off (one domain, `app.` and `api.`), so the
      session cookie stays `SameSite=Lax`.

**Secrets**
- [ ] Every secret — the connection strings, `Auth:Secret`, Stripe keys,
      the webhook secret, the Resend key, the Google client secret — in
      environment variables or the host's secret store, not in a file in
      the deployed folder or in git. `appsettings.Production.json` holds
      only what is not secret.
- [ ] None of them is a value used on the review server or in development.
- [ ] The database login the API uses is not a superuser and owns only the
      Leash databases.

**Who can get in**
- [ ] PostgreSQL is not reachable from the internet: bound to the private
      network or localhost, port 5432 closed at the firewall, and
      `pg_hba.conf` accepting only the API host and named administrators.
- [ ] Every person with server or database access has a **named** account
      — no shared logins — listed in `docs/staff-data-policy.md` §5 (U9),
      and their country in `docs/processors.md` row 7 (U5).
- [ ] Staff roles in the console given per `docs/staff-data-policy.md` §2;
      at most two admins.
- [ ] Server logs set as below.

## 7. Server logs (U8)

The API writes no log files (`stdoutLogEnabled="false"`); its errors go to
the scrubbed error log in the database. What does write files:

**IIS access logs (W3C).** On by default, and **IIS never deletes them**.
They hold each visitor's IP address, the URL and the user agent. Set, for
both sites (IIS Manager → the site → Logging → Select Fields):
- **Untick "URI Query"** (`cs-uri-query`). Since GDPR Phase 1 emailed links
  carry their token after `#`, which no server receives; dropping the query
  string keeps search terms and anything else in a query out of the log too.
- Leave "Cookie" unticked (the default): it would log the session cookie.
- Daily files ("Schedule: Daily").
- **Delete files older than 30 days** with a daily scheduled task. In a
  Command Prompt (not PowerShell) run as administrator:

  ```bat
  schtasks /Create /TN "Leash IIS log cleanup" /SC DAILY /ST 03:30 /RU SYSTEM /TR "forfiles /p C:\inetpub\logs\LogFiles /s /m *.log /d -30 /c \"cmd /c del @path\""
  ```

  Check the folder (`C:\inetpub\logs\LogFiles` by default, or the site's
  Logging → Directory) the next day.

**PostgreSQL's own log.** Keep `log_statement = 'none'` (the default):
statements carry people's data in their parameters. Keep a week, rotating
over itself: `logging_collector = on`, `log_filename = 'postgresql-%a.log'`,
`log_rotation_age = 1d`, `log_truncate_on_rotation = on`. Connection logging
(`log_connections`, `log_disconnections`) is useful evidence after a breach
and holds only addresses and user names: turn it on in production.

**`cloudflared`** writes nothing to disk unless started with `--logfile`.
Don't add it.

**The host's own logs** (load balancer, firewall, provider console): record
what each keeps and for how long in `docs/processors.md` row 1. Proposed:
30 days.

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

**`014_staff_access`** (GDPR Phase 6) adds `staff_access_log`: one row each
time a member of staff opens a screen showing people's data. New table
only, quick at any size. Run it **before** the API from the same build
starts: every admin screen that shows a person writes to it, and answers
500 without it. Its trigger refuses any change, and any deletion of a row
younger than 6 years; the retention job deletes older ones
(`Privacy:Retention:StaffAccessYears`, 6, not lower — shortening it is a
schema change). Deploy the frontend from the same build: admins get "Who
opened this person's data" on each user page.

**`015_privacy_lookup_indexes`** (GDPR Phase 7) indexes the messages and
reviews a person wrote, for their copy and their erasure. Indexes only; the
API runs with or without it (slower without), so it can go before or after
the deploy.

`007`, `008` and `015` only add indexes and are quick at today's size. On a large
database, build each index by hand first so writes carry on, then run the
script: it skips an index that already exists. Each script's header has the
exact indexes.

- **A plain table** (`007`'s `bookings`, `vet_appointments`, `payments`;
  `008`'s `api_stats_hourly`; `015`'s `messages` and `reviews`): `CREATE INDEX CONCURRENTLY` under the same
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
