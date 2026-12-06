# Leash — GDPR sign-off status (GDPR_PLAN.md Phase 7)

> **Not a sign-off.** Written by the development team on 2026-12-06 at the end of the build. It records
> what the software does, how that was checked, and what still has to be decided by the client, the
> lawyer and the accountant before Leash takes real people's data. Nothing here is legal advice, and
> none of the documents it lists has been approved by a lawyer. **Production sign-off is not met:**
> 11 of the 19 acceptance lines (GDPR_PLAN.md Part F) are true in the software; the other 8 wait on
> decisions, documents and a hosting choice that are outside the code.

## 1. The acceptance checklist, line by line

✅ true in the software, with the evidence · ⚠️ built, but a line depends on something still open ·
❌ not met.

| # | Part F line | | Evidence | What is left, and whose |
|---|---|---|---|---|
| 1 | Every column classified; an unclassified column fails the build | ✅ | `PersonalDataCoverageTests`; `docs/personal-data.md` (generated) | — |
| 2 | Every external store, log, backup and processor in the map; every configured integration has an entry | ⚠️ | 17 external locations in `PersonalDataMap.External`; the coverage test fails the build for an integration the map does not know | Three entries have no retention yet because the facts are unknown: the host and backups (**U1**), server logs (**U8**), staff copies outside the app (**U9**) — owner |
| 3 | Every purpose has a legal basis approved by the lawyer | ❌ | 19 purposes, each with a provisional basis (GDPR_PLAN.md B2) | Lawyer: B2, checklist §2 |
| 4 | Terms acceptance, notice acknowledgement and consent are separate records; consent withdrawn as easily as given | ✅ | Phase 2: `terms_acceptances`, `notice_acknowledgements`, `consents`; `LegalEndpointTests` | The documents themselves are drafts, `legalReview = pending` — lawyer |
| 5 | No public page contacts a third party except Stripe on checkout | ✅ | Phase 1; `WebSecurityPolicyTests`; the Phase 7 walk recorded no request to another host on any of 144 screen visits | — |
| 6 | Development mail logging cannot run in production and never logs links | ✅ | Phase 1 | — |
| 7 | The access package holds all the person's data and nothing private about others; portability only what they provided | ✅ | Phase 4; `ExportPlanCoverageTests`; the Phase 7 load run (§3): complete for a person with about 375,000 rows | The Art. 15(4) limits — lawyer, checklist §13 |
| 8 | Erasure covers every location, survives interruption, is idempotent, complete only after verification | ✅ | Phase 3; `ErasureTests`; the Phase 7 load run: verified complete for 100,000 activity rows and 35,000 bookings | — |
| 9 | Shared records stay correct for the other party | ✅ | Phase 3 (D4, D5, D6) | — |
| 10 | Logs keep no email or name of an erased person | ✅ | Phase 3 | — |
| 11 | A restored backup cannot bring back an erased account; the drill run on staging | ⚠️ | Phase 5: the register and the restore gate; `RestoreDrillTests` restores with real `pg_dump`/`pg_restore` | The drill on staging — needs a host (**U1**) |
| 12 | Every retention rule on schedule, batched, idempotent, tested both sides of its cut-off | ✅ | Phase 5; `RetentionTests` | Finance periods per country — accountant (**D3**) |
| 13 | Every indefinite retention has a written justification | ⚠️ | One rule is indefinite: published legal documents, which name the staff member who published them, are kept for as long as acceptances point at them (`docs/personal-data.md`, `legal_documents`) | The justification is in the map; the lawyer to confirm it |
| 14 | Privacy requests tracked with due dates; overdue visible; answers recorded | ✅ | Phase 4; `PrivacyTests` | — |
| 15 | Staff access authorized by role and audited, reads included | ✅ | Phase 6 (`staff_access_log`, `StaffAccessTests`); Phase 7: every GDPR endpoint × nine callers (§2) | The app cannot record direct database access — staff policy, **U9** — owner |
| 16 | International transfers documented with mechanism and, where needed, a TIA | ❌ | `docs/processors.md` lists every recipient and what is sent | The mechanism and TIA per recipient — lawyer (L1); the host — owner (**U1**) |
| 17 | Breach runbook and register exist; tabletop drill run | ⚠️ | `docs/breach-runbook.md` (with the register template, §7, and the drill, §8) | Where the register is kept, the breach lead, the authority — owner and lawyer; **the drill has not been run** |
| 18 | DPIA screening complete; DPIA done if required | ⚠️ | `docs/dpia-screening.md` | Whether a full DPIA is required — lawyer |
| 19 | Every Part B decision and every U-assumption resolved | ❌ | §4 | §4 |

## 2. Phase 7 checks

**The authorization walk** (`GdprAuthorizationWalkTests`, in the suite). Nine kinds of caller — signed
out, owner, caretaker, vet, shelter, ops, support + finance, privacy, admin — each call every endpoint the
GDPR work added: 19 staff endpoints, 12 self-service, 5 public. A caller without the role gets 403
(401 signed out) and nothing else; a caller with it never does. A guard test reads the routes from the
running app and fails if a GDPR route is added without joining the walk. A third test checks that one
person's privacy request is "not found" through every other person's self-service routes.
*Found along the way:* a malformed body is refused with 400 before the role check. That tells the caller
nothing, so it stays; the walk sends valid bodies so the role check is what answers.

**The browser walk.** The same nine callers at 1280 and 390 px, on a production build against a scratch
copy of the demo database: the public legal pages, sign-up, the guest booking form, the emailed-link pages,
Your data, Delete your account, each provider's own profile, and the privacy, retention, legal and account
screens of the console (allowed, or "Staff only"). On every screen: the expected heading, no error screen,
no server error, no script error, no request to another host, no sideways scroll. 144 screen visits, **854 checks, none
failed.**

## 3. The load run

A scratch database built from `petapp.sql` and the demo data, then filled (1.8 GB): 10,000 more owners,
305,000 bookings, 930,000 messages, 220,000 notifications, 700,000 activity rows over 12 months, 2.2
million API requests over 25 days. Three people with very large histories:

- **Hana**, owner: 40 pets, 5,000 bookings, 30,000 messages, 2,000 orders, 1,000 vet visits, 2,000 health
  records, 15,000 notifications, 100,000 activity rows, 200,000 API requests.
- **Ava**, caretaker: 35,000 bookings received, 120,000 messages, 100,000 activity rows.
- **Naomi**, vet: 1,000 appointments.

Release build, through HTTP, on the development PC; median of 3 where repeated. "Before" is the code at
Phase 6; "after" is with the three changes below. Each ran on its own fresh copy of the same database.

| | Before | After |
|---|---|---|
| An ordinary owner: copy of their data (request + JSON) | 284–392 ms | 267 ms |
| An ordinary owner: delete now | 391–504 ms | 262 ms |
| What blocks deletion (Hana / Naomi) | 46 / 44 ms | 6 / 3 ms |
| Naomi: copy, JSON / HTML | 101 / 179 ms | 62 / 60 ms |
| Ava: copy, JSON (55 MB) / HTML | 1.07 / 0.66 s | 0.85 / 0.47 s |
| Hana: copy, JSON (141 MB) / HTML (1.3 MB) | 2.6 / 1.4 s | 2.6 / 1.0 s |
| Hana: staff download of the same | 1.8 s | 1.7 s |
| Ava: deleted by an admin | 1.14 s | 0.73 s |
| Hana: delete now | 15.0–21.5 s | 17.7 s (29.7 s on a copy not yet in memory) |

Every copy held every row (section counts checked against what was generated); every erasure finished
`completed` with its verification step passing. What remained afterwards was what the rules keep: messages
reading "Message deleted", 40 pets kept as "A pet" because vet appointments point at them, order addresses
kept for finance (D3), and the API request log, which expires on its own after 30 days.

**Changed** (in this commit):

1. **Erasure on the partitioned logs** (`ErasureRepository.RunBatchAsync`). For a person with many activity
   rows, each 1,000-row batch read the whole activity log: 365 ms a batch at 700,000 rows, and growing with
   everybody's rows. It now probes each partition by primary key: 56 ms. Hana's step is still ~15 s on
   this PC, because it is bound by disk writes (100,000 rows rewritten, one commit per batch), not by
   finding the rows.
2. **"This person's caretaker, vet or shelter profile"** is now compared with `=` instead of `IN (…)`
   (`ExportPlan`, `ErasureRepository`). A person has at most one of each, and inside an `OR` the `IN` form
   made Postgres read the whole bookings or appointments table.
3. **Indexes on the messages and reviews a person wrote** (`db/changes/015`). An ordinary person's erasure
   read the messages table 5 times (2 million rows for 90 messages); now none.

**Known costs, not changed:**

- **Delete now runs inside the request.** For Hana it takes 15–30 s. A proxy that cuts requests at 30 s
  would show her an error although the job finishes (the job is resumable, Phase 3). Ordinary accounts take
  well under a second. If real accounts approach this size, "now" should answer at once and finish in the
  background, as the 7-day path does.
- **The JSON copy is built in memory.** Hana's is 141 MB, almost all of it 200,000 API requests in 30
  days. A real account making 6,700 requests a day is unlikely; if one does, the requests section should be
  streamed or summarised.
- **"Messages sent to you"** reads the messages table once (~140 ms at 930,000 messages). Rewritten to
  use the index it is faster for an owner (11 ms) but slower for a busy caretaker (455 ms), so it stays.

## 4. Decisions still open

From `Decisions.cs`, which the generated `docs/personal-data.md` lists in full. Closed: D1, D2, D4–D10,
D14, D17 (client, 2026-12-03 and 2026-12-05) and the image rule.

| # | What | Who | Blocks |
|---|---|---|---|
| B1 | Roles of vets and shelters (built on the recommended answer) | Lawyer | Go-live |
| B2 | The legal basis of each purpose | Lawyer | Go-live |
| B6 | Retention by log category, notably 6 years for staff actions | Client, lawyer | Go-live |
| D3 | Finance record periods per country and document type | Accountant | Go-live |
| D11 | Export format (built: HTML + JSON; portability JSON) | Client | — (built on the default) |
| D12 | Everything in the EU/EEA where available | Client | Choosing the host |
| D13 | No marketing email for now (built: not offered) | Client | Before any marketing |
| D15 | Privacy request records kept 3 years | Lawyer | Go-live |
| D16 | Minimum age 18, and what to tell a younger person | Lawyer | Go-live |
| D18 | Acceptance and consent records after deletion (built: deleted) | Lawyer | Go-live |
| U1 | Host, database, backups, region | Owner | Go-live, the staging drill |
| U2 | Resend sending region and DPA | Owner | Turning email on |
| U3 | Stripe contracting entity and role | Owner, lawyer | Turning payments on |
| U4 | Who runs caretaker background checks, and what is kept | Owner | Go-live |
| U5 | Where the team works from | Owner | Go-live |
| U6, U7 | Vets' and shelters' record-keeping duties (built on the recommended answer) | Lawyer | Go-live |
| U8 | Server logs and their retention on the real host | Owner | Go-live |
| U9 | Staff copies of data outside the app; who holds database credentials | Owner | Go-live |

## 5. For the lawyer

Each of these is a draft by the development team, marked as such inside, and none is lawyer-approved.
The questions are collected, numbered, in `docs/legal/lawyer-review-checklist.md` (16 sections, with a
summary of blockers at the end); start there.

| Document | What it is | What to decide |
|---|---|---|
| `docs/legal/lawyer-review-checklist.md` | Every legal question the build raised | All 16 sections |
| `docs/personal-data.md` | The records of processing, generated from the code: every table and column, purpose, basis, retention, what export and erasure do; the external locations; the open decisions | B2 bases; the retention periods (B6, D15); the one indefinite rule (§1 line 13) |
| The retention table | `docs/personal-data.md`, "Retention", and GDPR_PLAN.md B6 | B6, D3, D15 |
| `docs/processors.md` | Every recipient of personal data and what is sent | Processor or controller per row; transfer mechanism and TIA (L1, L2) |
| `docs/dpia-screening.md` | The facts that bear on whether a DPIA is required | Whether it is |
| `docs/breach-runbook.md` | The breach procedure, register template and drill | The authority, thresholds, the messages (checklist §15) |
| `docs/staff-data-policy.md` | The rules for staff | Notice to staff and employee representation (§14); second factor (§16) |
| `docs/legal/privacy-notice.md`, `terms-of-service.md`, `cookie-policy.md` and the three provider agreements | The documents people accept | Wording, roles, consumer rules (§2, §6–§12) |
| This document | Where the software stands | — |

## 6. Before real people's data

1. The owner answers U1–U9 and chooses the host (EU/EEA).
2. The lawyer answers the checklist; the documents are revised and published as approved
   (`legalReview = approved`, with the approval reference).
3. The accountant answers D3.
4. On staging: the restore drill (deploy/README.md, "Restoring a backup") and the breach tabletop drill
   (`docs/breach-runbook.md` §8), each recorded.
5. Every staff member reads and signs `docs/staff-data-policy.md`.
6. This document is revised, and each ⚠️ and ❌ line above is closed or accepted in writing by the client.
