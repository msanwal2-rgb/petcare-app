# Leash — processors and international transfers

> **DRAFT — PENDING LEGAL REVIEW.** Written by the development team on 2026-12-05 (GDPR_PLAN.md Phase 6, B5,
> G18) from what the code sends where. It is not legal advice. Each row must be checked by the client's
> lawyer: whether the recipient is a processor (Art. 28) or an independent controller, which contract
> covers it, and whether a transfer outside the EU/EEA needs a mechanism (Art. 44–49) and a transfer impact
> assessment. **[open]** marks what nobody has answered yet (GDPR_PLAN.md A4); **[Lawyer]** a legal
> question; **[Owner]** a fact or decision only the client has.

## How to keep this register

- **A new integration adds its row here in the same commit** as its rule in `PersonalDataMap.External`
  (ARCHITECTURE.md §2, Step 1b). `PersonalDataCoverageTests` fails the build for an integration the map
  does not know; this register is the review half.
- **Owner of the register:** [Owner — name the person who keeps it and signs off each row].
- **Review:** before go-live, then once a year and whenever a provider changes its subprocessors or region.
  Providers announce subprocessor changes by email or a subscribed page: subscribe the privacy inbox.
- Contracts (DPAs, SCCs) are kept **outside this repository**, with the company's other contracts. This
  register says where each is, not what it says.

## What the code sends outside Leash

Checked on 2026-12-05. The API contacts exactly one host by name (`api.resend.com`, `ResendMailer`); Stripe
is reached through its .NET SDK; Google sign-in through ASP.NET's OAuth handler. The web app loads nothing
from another host except Stripe.js on the card step (Content-Security-Policy, `WebSecurityPolicyTests`).
Nothing else — no analytics, no CDN, no error-reporting service, no fonts, no maps, no uploads.

| Recipient | Purpose (GDPR_PLAN.md B2) | Personal data sent | When | Status in code |
|---|---|---|---|---|
| **Hosting provider** (API, web app, database, backups, register) | everything | everything | always | **[open] U1** — not chosen |
| **Resend** | P10 notifications, P1 account emails | recipient address, subject, message text (names the other party: "Rosa accepted your booking for Biscuit") | each email | built; off until `Email:ResendApiKey` is set |
| **Stripe** (server) | P6 payments | on the Stripe customer: name, email, Leash user id (`StripeProviders.cs`); each payment's amount and what it is for | membership checkout, card payments, refunds | built; payments run in demo mode until `Payments:Provider=stripe` |
| **Stripe** (Stripe.js in the browser) | P6 payments; Stripe's fraud prevention | the visitor's IP address and device signals; card details go to Stripe only, never to Leash | card step only | built; never loads with the demo provider |
| **Google** (sign-in) | P1 sign-in | Google receives the sign-in request; it sends Leash name, email and Google id | when a person chooses Google | built; off until `Auth:Google:*` is set |
| **Cloudflare** (quick tunnel) | making the review server reachable | every request and response passing through: IPs, URLs, cookies, page content | review server only | in use for review (`deploy/README.md`) |
| **Development and support team** | maintenance, support | whatever they open | when they work | **[open] U5** — where they work from |

Not integrated, so not listed: a carrier for store deliveries, SMS, push notifications, analytics,
background-check providers (U4), accounting software. Each needs a row before it is connected.

## The register

One row per recipient. "DPA" is the data processing agreement under Art. 28(3); "SCCs" the European
Commission's standard contractual clauses (2021/914); "DPF" the EU–US Data Privacy Framework adequacy
decision, which covers a US company only if it is certified under it; "TIA" a transfer impact assessment.

### 1. Hosting provider — [open] U1

| | |
|---|---|
| Role | Processor **[Lawyer to confirm]** |
| Purpose | Runs the API, the web app, PostgreSQL (the main database and the deleted-accounts register), backups and point-in-time logs, server logs |
| Data | Everything in `docs/personal-data.md` |
| Region | **Required: EU/EEA** for the database, backups, logs and the register (deploy/README.md, "EU hosting checklist"). [Owner] to record the provider, the region and the data-centre country |
| Subprocessors | The provider's published list **[Owner]** — attach the link and the date checked |
| Remote access | The provider's own support staff, by the provider's terms; Leash's team per row 7 |
| DPA | **To sign** — most hosts offer one in their terms; [Owner] to record which and where it is kept |
| Transfer mechanism | None needed if everything, including the provider's support access, stays in the EU/EEA. If the provider is a non-EU company or gives non-EU staff access: **[Lawyer]** |
| TIA | Only if a transfer exists **[Lawyer]** |
| Backups | 35 days, encrypted, in the EU/EEA (D14). The restore drill and the register (Phase 5) are in deploy/README.md |

### 2. Resend — email

| | |
|---|---|
| Role | Processor **[Lawyer to confirm]** |
| Purpose | Sends account emails (verification, password reset, deletion and privacy-request notices) and notification emails |
| Data | Recipient address; subject; message text, which can name the other person in a booking and a pet. No attachment is ever sent |
| Region | Chosen in Resend's dashboard when the sending domain is added, not in code. **[Owner] U2: add the domain in the EU region (`eu-west-1`, Ireland)** before setting `Email:ResendApiKey` |
| Subprocessors | Resend's published list **[Owner]** to check — an EU sending region does not by itself mean every subprocessor and every support access is in the EU |
| Remote access | Resend's staff, by its terms **[Owner]** |
| DPA | **To accept** — Resend publishes one **[Owner]** to accept and file |
| Transfer mechanism | Resend is a US company. Account data and logs may be processed in the US whatever the sending region: **[Lawyer]** — DPF certification (check the DPF list) or SCCs in its DPA |
| TIA | **[Lawyer]** if SCCs are relied on |
| Retention at the provider | Resend's own log retention **[Owner]** to record; a sent email cannot be recalled |

### 3. Stripe — payments

| | |
|---|---|
| Role | **[Lawyer] U3.** For processing payments for Leash, Stripe generally describes itself as a processor; for its own fraud prevention and legal duties (anti-money-laundering, financial regulation), as an independent controller. The lawyer decides how each purpose is presented in the privacy notice |
| Purpose | Membership subscriptions, card payments for orders, adoption fees and vet visits; refunds |
| Data | Customer: name, email, Leash user id. Payment: amount, currency, what it is for (order, membership, adoption, visit), card brand and last four digits (returned to Leash), status. Card numbers never reach Leash |
| Region | Which Stripe company Leash contracts with is in the Stripe account's services agreement **[Owner] U3** — record it here. Stripe group companies outside the EU (notably in the US) are involved in processing |
| Subprocessors | Stripe's published list **[Owner]** |
| Remote access | Stripe's |
| DPA | Stripe's DPA, part of its services agreement **[Owner]** to confirm and file |
| Transfer mechanism | **[Lawyer]** — DPF and/or SCCs as Stripe's DPA states |
| TIA | **[Lawyer]** |
| Erasure | Leash deletes the Stripe customer through the erasure job once Leash's own finance records allow (Phase 3); charges and invoices stay at Stripe under its legal duties |
| Live? | **No** — demo mode. Nothing reaches Stripe until `Payments:Provider=stripe` |

### 4. Google — sign-in

| | |
|---|---|
| Role | Independent controller for the person's Google account **[Lawyer to confirm]** |
| Purpose | Optional sign-in with Google |
| Data | Google learns that the person signed in to Leash; Leash receives name, email and Google id. The profile picture is not used (Phase 1, G6) |
| Region | Google's, worldwide |
| DPA | None — Leash does not instruct Google; Google's terms for OAuth apps apply |
| Transfer mechanism | **[Lawyer]** whether Leash's redirect to Google is a transfer by Leash, and how the privacy notice discloses it |
| Live? | **No** — off until `Auth:Google:ClientId` and `ClientSecret` are set |

### 5. Cloudflare — the review server's quick tunnel

| | |
|---|---|
| Role | Would be a processor for any real person's data passing through it |
| Purpose | Makes the review PC reachable from the internet (`cloudflared tunnel --url …`) |
| Data | Every request and response, decrypted at Cloudflare's edge: IP addresses, URLs, the session cookie, page content |
| Region | Cloudflare's global network |
| DPA | **None.** A quick tunnel runs without a Cloudflare account, so there is nothing to accept a DPA under |
| Rule | **The review server holds demo data only.** Real people's data must never be served through a quick tunnel. If Cloudflare is used in production, it is through an account with Cloudflare's DPA accepted, and it gets a full row here **[Lawyer]** |

### 6. Leash's own logs — no third party

Kept on the host (row 1), listed so nobody goes looking for a provider: the API request log (30 days), the
error log (90 days, scrubbed), the activity log (12 / 24 months), the audit log and the staff access
records (6 years, B6). IIS and proxy logs: see deploy/README.md, "Server logs" (U8).

### 7. Development and support team — [open] U5

| | |
|---|---|
| Role | Employees: part of Leash. Contractors or an agency: processors, needing a DPA **[Lawyer]** |
| Purpose | Building and maintaining Leash; answering support questions |
| Data | Whatever they open. In the admin console every screen showing a person's data is recorded (staff access records, Phase 6). Direct database access is not recorded by the app — see `docs/staff-data-policy.md` |
| Where they work from | **[Owner] U5** — list each person or company and their country |
| Transfer mechanism | Access from outside the EU/EEA is a transfer. **[Lawyer]**: an adequacy decision for that country, or SCCs with the contractor, and a TIA |
| Contract | Employment or contractor terms with confidentiality; a DPA for contractors **[Owner]** |

## Open items

| # | What | Who | Blocks |
|---|---|---|---|
| U1 | Choose the host; record provider, region, subprocessors, DPA | Owner | Go-live |
| U2 | Add the Resend sending domain in `eu-west-1`; accept Resend's DPA; record Resend's log retention | Owner | Turning email on |
| U3 | Record which Stripe company the account contracts with; confirm the DPA | Owner, then lawyer | Turning payments on |
| U5 | List who works on Leash and from which countries | Owner | Go-live |
| U8 | Server log settings and retention on the real host | Owner | Go-live |
| L1 | Processor or controller, per row; transfer mechanism and TIA for Resend, Stripe and any non-EU access | Lawyer | Go-live |
| L2 | How the privacy notice names each recipient and transfer (`docs/legal/privacy-notice.md` §4 and §5) | Lawyer | Go-live |
