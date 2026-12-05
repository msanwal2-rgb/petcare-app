# Leash — DPIA screening (provisional)

> **Provisional — for the client's lawyer to decide.** This is a *screening*: it sets out the facts that bear
> on whether a full data protection impact assessment (GDPR Art. 35) is required before launch. It does not
> decide that question. Written 2026-12-03 for GDPR_PLAN.md Phase 0 (controls updated after Phase 1), from the code and from
> `docs/personal-data.md` (the personal data map). Facts marked **[open]** are not known yet (GDPR_PLAN.md A4).

## 1. The service in one paragraph

Leash is a pet-care marketplace hosted in the EU. Pet owners keep profiles of their pets (including the
pets' health records), book caretakers and vets, message them, review them, buy pet supplies, pay for a
membership, and apply to adopt animals from shelters. Caretakers, vets and shelters keep provider profiles.
Leash staff run an admin console that includes an audit log, an activity log of every business action, and
request and error logs with IP addresses. Payments go through Stripe; email through Resend; optional sign-in
through Google.

## 2. Art. 35(3) — the cases where a DPIA is always required

| Case | Applies? | Why |
|---|---|---|
| (a) Systematic and extensive evaluation of personal aspects, by automated processing incl. profiling, with legal or similarly significant effects | **No** | No automated decision about a person. Provider ratings are averages of reviews; the admin leaderboards (P14) rank people by bookings and spend for internal analysis only, with no decision attached |
| (b) Large-scale processing of Art. 9 or Art. 10 data | **Not on current facts** | No Art. 9 data by design (animal health is not Art. 9). Art. 10 is **possible** in one place — caretaker background checks (see 3.2) — and its scale depends on U4 **[open]** |
| (c) Systematic monitoring of a publicly accessible area on a large scale | **No** | No cameras, no tracking of public spaces |

## 3. The EDPB criteria (WP248 rev.01)

The EDPB's guidance says processing meeting **two or more** of these nine criteria will in most cases need
a DPIA. Supervisory authorities' own lists (e.g. the German DSK "Muss-Liste") add specific cases; the lawyer
should check the list of each launch country.

| # | Criterion | Leash | Assessment |
|---|---|---|---|
| 1 | Evaluation or scoring | Provider star ratings (P8); admin leaderboards of who books, earns and spends (P14) | **Borderline.** Ratings are public and shape a provider's business; leaderboards are internal only. No profiling of owners |
| 2 | Automated decision with legal or similar effect | None | **No** |
| 3 | Systematic monitoring | Every API request is logged with user id, IP and user agent for 30 days; every business action for an unlimited time (activity log, D7); staff actions in an audit log kept forever | **Yes, arguably.** It is monitoring of the service's own users for security and operations, not of their lives — but it is systematic, and the activity log has no end date today |
| 4 | Sensitive or highly personal data | Possible Art. 10 data (background checks, **[open]** U4); location (owners' coordinates, providers' service areas, P15); free text in 45 columns that may reveal a person's health or name others; adoption applications describe a household | **Yes, partly.** Location and household data are "highly personal" in the EDPB's sense; Art. 10 only if U4 confirms it |
| 5 | Large scale | Unknown before launch. Built and load-tested for millions of log rows; user numbers not forecast | **[open]** — the client's launch forecast decides this |
| 6 | Matching or combining datasets | The admin console joins bookings, payments, activity and request logs per person (the user page, the leaderboards) | **Borderline.** Combination is within one service for its own purposes, not of datasets collected for different purposes |
| 7 | Vulnerable data subjects | No age check today (G14); adoption forms count children in the household (counts only, unnamed) | **Low**, if the minimum age (D16) is enforced in Phase 2 |
| 8 | Innovative use of technology | None — a conventional web marketplace | **No** |
| 9 | Prevents exercising a right or using a service | Reviews could affect a provider's trade; no refusal of service based on profiling | **No** |

## 4. The specific questions Phase 0 was asked to screen

### 4.1 Location data

- Owners: city, state and exact coordinates (`users.lat`, `users.lng`) for search (P15). D17 proposes
  rounding to about 1 km; search does not need more.
- Providers: clinic or shelter address and coordinates are published so owners can find them; caretakers
  publish a service radius.
- Store: shipping addresses on orders (kept for the statutory period, D3).
- No continuous location tracking, no device location.

**Screening view:** location is stored, not tracked. Rounding owners' coordinates (D17) removes most of the
risk.

### 4.2 Possible criminal-offence data (Art. 10)

- `caretaker_profiles.backgroundCheckStatus` holds only `verified`, `pending` or `none`, set by a support
  staff member by hand. The app calls no check provider and stores no certificate.
- The same staff action can save a free-text note, kept in `admin_audit_log.metadata` (forever today). That
  note is where criminal-record details would end up if staff wrote them.
- `users.suspendedReason` is free text written by staff and could describe an offence.

**Screening view:** whether Art. 10 data is processed depends on **U4** — who runs the checks, what they are
(e.g. a criminal-record certificate), and what is kept outside the app **[open]**. If checks involve
criminal records, Art. 10 needs a basis in Union or member-state law, and the free-text note should be
removed or constrained (a Phase 1 or Phase 6 change).

### 4.3 Monitoring of users

- Request log: every call, with user id, IP, user agent, path and redacted query — 30 days.
- Error log: scrubbed messages, user id, IP — 90 days.
- Activity log: every business action, actor and subject, IP — **12 months for sign-in events, 24 months
  for the rest, IP cleared at 90 days** (D7, approved 2026-12-05; enforced by the retention job since
  Phase 5).
- Audit log: every staff change — 6 years (B6, lawyer to confirm); summaries name accounts by id, not
  email (G3, closed in Phase 3).
- Staff **reads** of personal data: since Phase 6 every admin screen that shows a person writes a staff
  access record (who, which screen, which accounts, when) — 6 years, append-only, admins only (G13).
  This is itself monitoring of staff (lawyer-review-checklist.md, question 14).
- Infrastructure access logs (IIS) are on by default and never deleted; deploy/README.md §7 now sets them
  to 30 days without query strings — to be applied on the real host **[open]** U8. Since Phase 1 emailed
  links no longer put their token in the URL, so new logs hold no working sign-in links.

**Screening view:** the strongest single factor. An indefinite activity log with IP addresses is hard to
justify as proportionate; the retention periods in GDPR_PLAN.md B6 are the main mitigation.

### 4.4 Scale

Not known before launch **[open]**. The lawyer may wish to set a threshold (users, bookings per month) at
which this screening is revisited.

## 5. Screening result (for the lawyer to confirm)

On current facts, **two EDPB criteria are met or arguably met — systematic monitoring (3) and sensitive or
highly personal data (4)** — with large scale (5) unknown and two more borderline (1, 6). By the EDPB's
rule of thumb that points towards carrying out a DPIA, or recording a reasoned decision not to.

The planned controls that would most reduce the risk, if the lawyer prefers to record a reasoned decision:

| Risk | Control | Phase |
|---|---|---|
| Indefinite activity and audit logs | Per-category retention (B6, D7); no emails in audit summaries (G3) | 3, 5 — **done** |
| Third-party hosts learning visitors' IPs | Fonts and images served by Leash; only Leash's own photos accepted; CSP (G5, G6) | 1 — **done** |
| Reset tokens in access logs | Tokens out of URL query strings (G21, **done** in Phase 1); access-log retention 30 days, no query strings (deploy/README.md §7; applied per host, U8) | 1, 6 — **documented** |
| Possible Art. 10 data | Settle U4; remove or constrain the free-text check note | 0 (U4), 6 |
| Exact owner location | Round coordinates (D17) | 5 — **done** |
| Unaudited staff reads | Staff access records (G13) | 6 — **done** |
| A breach handled late or badly | Breach runbook, register and drill (G19, `docs/breach-runbook.md`) | 6 — **written; drill pending** |
| Erasure incomplete | Map-driven, verified erasure (G1, G2) | 3 — **done** |

## 6. Open items this screening depends on

U1 (hosting and backups), U4 (background checks), U8 (infrastructure logs), U9 (staff exports outside the
app), D7 (activity retention), D16 (minimum age), D17 (coordinates), and the launch scale forecast.
