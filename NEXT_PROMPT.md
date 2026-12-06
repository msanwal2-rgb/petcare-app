# Leash — next session brief

**How to use this file.** Tick the boxes in §1 (or write a note), then paste
the whole file into a new chat. The session does only what §1 asks for;
anything left blank stays as it is. For a feature not listed here, use
`FEATURE_PROMPT.md`.

**The recommended next feature is S — the shelter dashboard.** It is the one
client request left unfinished: in the 2026-11-08 round the vet, caretaker
and owner dashboards were rebuilt, and the shelter's was left as the
reference had it, waiting on the client's brief. It also closes the adoption
screen gaps the client has not yet decided (B1, B4, B5 belong on that page).

Read AGENTS.md, HANDOFF.md §0, STATUS.md (§3-D, §3-M10, §4) and
ARCHITECTURE.md before writing code.

### The short version — paste this to start S with the recommended answers

> This repo is Leash. Read AGENTS.md, HANDOFF.md §0, STATUS.md (§3-D, §3-M10
> and §4), ARCHITECTURE.md and NEXT_PROMPT.md, then build **work package S —
> the shelter dashboard** with every recommended answer in NEXT_PROMPT.md §1-S
> (B1, B4 and B5 included; B2 and B3 not). Work on a new branch
> `shelter-dashboard` from the current `gdpr` head. Tests first; `cd API &&
> dotnet test`, `cd web && npm run build && npx oxlint src --deny-warnings`
> and `./db/verify.sh` must pass; walk it in the running app as a shelter, an
> applicant and support staff at 1280 and 390 px; update STATUS, HANDOFF and
> ARCHITECTURE; then commit once as rehman427 with no Co-Authored-By line.
> Don't push. I may already have the API (:5001) and Vite (:5173/5174)
> running — check the ports, use mine, never stop my servers, and stop any
> you start. Never print secrets from .env.local. The root folders (app/,
> lib/, components/, prisma/, tests/, scripts/e2e) are the old reference
> app — read them if useful, never edit or run them.

---

## 1. Choices — fill these in

### S — The shelter dashboard

**Layout** — the same shape as the vet's and caretaker's, so every dashboard
looks alike:

- [ ] **Recommended:** three cards → **Applications to review** → **Your
      animals** (listed, and not yet listed) → **Recently adopted** → the
      shelter's listing strip at the foot (`ProfileStrip`, as on the vet's).
      No calendar: shelters have no appointments to put on one.
- [ ] Something else: > _..._

**The three cards** (counted by the API over every row, like the others):

- [ ] **Recommended:** *Animals in care* (listed + not yet listed) ·
      *Waiting for a decision* (submitted or under review) · *Adopted this
      year*
- [ ] Different cards: > _..._

**Applications to review** — oldest first, as today, plus the fixes:

- [ ] **B4 (recommended):** "Approve" only on an application under review;
      "Decline" also on an approved one, saying any fee paid is refunded.

**Your animals** — the shelter manages its listings here:

- [ ] **B1 (recommended):** "List for adoption" on an animal not yet listed
      opens a form (fee, headline, story, the yes/no/unknown answers, energy,
      special needs, neutered, microchipped, intake date); saving makes a
      draft, "Publish" makes it public; listed animals get Edit and Withdraw;
      a withdrawn or adopted listing can be relisted.
- [ ] **B5 (recommended, needed by B1):** the shelter sees its own drafts and
      withdrawn listings; "not yet listed" means no listing at all.

**Optional, not on the shelter page:**

- [ ] **B3** The applicant sees on their application that the fee is paid.
- [ ] **B2** Support staff can reverse a completed adoption from the console:
      [ ] (a) an "Adoptions" page listing completed adoptions with Reverse
      (recommended) · [ ] (b) a field for an application id.

### Other decisions still open from the original build

- **D1 Payments:** [ ] stay on the demo provider · [ ] go live with Stripe
  (test mode first; the client provides `sk_…`, `pk_…`, `whsec_…` and the
  Leash Plus `price_…`)
- **D3 (R7) Who may override an open booking when completing an adoption:**
  [ ] the shelter, after being shown what is cancelled (as built) · [ ] support
  staff only
- **D4 Prescription refills:** [ ] one refill per unit bought (as built) ·
  [ ] one per order line
- **D5 Other gaps:** [ ] **C1** remove a pet that has health records (soft
  delete) · [ ] **C2** give refills back when an order is cancelled · [ ] **C3**
  Google sign-in (the client provides the OAuth client id and secret)

### Notes from the client
> _(anything else they said)_

---

## 2. State of play (2026-12-06)

- **Built:** every module M0–M10; the client rounds — dashboards (vet,
  caretaker, owner), published availability, guest booking, admin
  monitoring; and **GDPR Phases 0–7**. 1568 xUnit tests pass; the web build
  and oxlint are clean; `./db/verify.sh` prints IDENTICAL.
- **Branches:** the GDPR work is on `gdpr` (one commit per phase, Phase 7
  last), **not pushed and not merged** into `main`. Start the next branch from
  `gdpr` unless the owner says otherwise.
- **Change scripts end at `015`**; the next is `016`. `petapp_dev` has all of
  them; the review server's `leash_review` stops before `009` (§5).
- **GDPR sign-off is not met** — that waits on people, not code
  (`docs/gdpr-signoff.md`; the client-facing summary with the questions is
  `docs/client/Leash-GDPR-changes-and-open-questions.pdf`).

### Things already established — do not re-investigate

- **Stripe is set up exactly like the reference app**: real Stripe code, run
  on the demo provider with no keys; neither app has ever run against Stripe.
  Ours is tested with fakes. Our demo provider sells Leash Plus; our adoption
  fee page shows Stripe's card form when Stripe is on.
- **The adoption gaps B1–B5 are all in the reference too**, ported as they
  were. A tick in §1 is the instruction to change them, including the API
  changes they name.

---

## 3. Work packages — do the ones §1 asks for, S first

Each is one commit, finished before the next (§6).

### S. The shelter dashboard (with B1, B4, B5 when ticked)

The design follows §3-D: reuse the dashboard pieces the vet and caretaker
use (the cards, the listing strip, the panels), so it looks and moves like
them.

- **API — the cards.** A shelter stats read beside the existing ones
  (`GET /shelters/{id}/stats`, the shelter only; others 403/404 as the vet's
  is), counted in SQL over every row, in `IDashboardService` /
  `IDashboardRepository`. "This year" is the viewer's year: the client sends
  its local start, clamped on the server as `from` is today.
- **API — B5.** `GET /adoptions/listings/mine` (shelter only, every status,
  keyset with total). The public directory stays available-only.
- **B1 — listings.** No API change: create (`POST /adoptions/listings`, a
  draft), publish/withdraw/relist (`PATCH …/{id}/status`), edit
  (`PATCH …/{id}`). No reference screen exists — design the form in the style
  of the vet profile form, and note it in STATUS §3-M10 as a client-requested
  change.
- **B4 — the buttons.** `ShelterDashboard.tsx` only; the API already refuses
  the first and allows the second.
- **Tests first**: the cards' counts and their gate in
  `DashboardServiceTests` / `DashboardEndpointTests`; `/mine` in
  `AdoptionEndpointTests` (shelter only, every status, another shelter's not
  shown, an owner 403).
- **Privacy by design** (ARCHITECTURE Step 1b): no new column is expected; if
  one is added it needs its `PersonalDataMap` rule. The shelter already sees
  its applicants — nothing new is disclosed.
- **Walk**: a shelter with applications, listings and an adoption; the empty
  shelter (no profile yet); an applicant; at 1280 and 390 px.

### B2 / B3 (when ticked)

- **B3**: add `paymentStatus` (null without a payment) to the application the
  applicant reads, and show "Fee paid" with its date, or "Payment in
  progress", instead of the Pay button. Pin it in `AdoptionEndpointTests`.
- **B2 (a)**: `GET /admin/adoptions?status=completed` (support role, keyset
  with total) and an "Adoptions" console page with Reverse and a reason
  prompt (`POST /admin/adoptions/{id}/reverse`, already audited). It shows
  people's data to staff, so it **records a staff access record**
  (`IStaffAccessLog.RecordAsync`, a new `StaffAccessKinds` value) and joins
  `GdprAuthorizationWalkTests`' list (ARCHITECTURE Step 1b).

### A. Go live with Stripe (D1 = go live)

Configuration, not code — `deploy/README.md` §4: the server's
`Payments:Provider=stripe` with the secret and webhook keys, the frontend's
publishable key in `config.js`, the webhook endpoint registered in Stripe,
the Leash Plus price id in `plans`. Then, in **test mode**, one of each:
a store order, a 3-D Secure card, Leash Plus, an adoption fee, a refund from
the console and one from Stripe's dashboard; record the results in STATUS §4.
Never put a secret key in the repository; if keys are pasted in a chat, tell
the owner to rotate them. Stripe is already in `docs/processors.md` — its
row's open cells (U3) must be filled before real payments.

### C. Product gaps (D5)

- **C1 — pet soft delete**: `db/changes/016_pet_deleted_at.sql` adds
  `pets."deletedAt"`; every pet read, the access predicates, search and the
  dashboards ignore deleted pets; the health record stays for the vets who
  wrote it. Add the column's `PersonalDataMap` rule. Settle with the client
  what a bereaved owner still sees.
- **C2 — refills back**: record which prescription each order line drew on,
  and give it back in the cancellation's transaction. Map the new column.
- **C3 — Google sign-in**: configuration only (`Auth:Google:*`, the redirect
  URI); walk a first sign-in, a returning one, and linking to an existing
  email account. Google is already in `docs/processors.md`.

### D. Small decisions (D3, D4)

- **D3 = support staff only**: refuse `force` from the shelter in
  `AdoptionTransferService.CompleteAsync`; a staff endpoint and console button
  to force it (audited, and a staff access record if it shows people).
- **D4 = one per line**: one constant in `Services/PrescriptionCover.cs` and
  its tests. Either answer moves the item from STATUS §4 to §5.

---

## 4. What not to change

- The two-site deployment (API :8080, SPA :8081; `config.js` +
  `Cors:Origins`; `credentials: "include"`). Development: the API on :5001,
  Vite on :5174 on this PC (:5173 belongs to another project), no proxy.
- Everything in STATUS §5 and HANDOFF §4 — including: only
  `TransferPetAsync` moves a pet's owner; reversing an adoption does not
  refund; the demo provider sells Leash Plus.
- The GDPR machinery: a new column, integration or staff screen follows
  ARCHITECTURE Step 1b; `PersonalDataCoverageTests`, `ErasurePlanCoverageTests`,
  `ExportPlanCoverageTests` and `GdprAuthorizationWalkTests` must stay green.

## 5. For the owner, whatever the client says

1. **Before the next review-server deploy**: add `"Email": { "Provider":
   "none" }` and the deleted-accounts register setting to its
   `appsettings.Production.json`, run `db/changes/009` to `015` on
   `leash_review`, redeploy from an elevated PowerShell
   (`.\deploy\publish-iis.ps1`), then publish the terms, privacy notice and
   cookie policy from Admin → Legal (as pending legal review). STATUS §4 has
   the full list.
2. **Decide when to push `gdpr`** and merge it into `main`; the first push is
   also the first CI run. `npm audit` fails on two findings (STATUS §4) —
   deal with them first or CI fails.
3. **Send the GDPR questions** (`docs/client/…pdf`) to the client and lawyer.

## 6. How to work

- One package at a time, finished before the next: `cd API && dotnet test`
  green (~20 min; never run two test runs at once — they share the
  database), `cd web && npm run build && npx oxlint src --deny-warnings`
  clean, `./db/verify.sh` IDENTICAL, walked in the running app (a production
  build — `npx vite preview --port 5174` — for anything that counts requests,
  since development mode fetches twice), STATUS, HANDOFF and ARCHITECTURE
  updated — then **commit** as `rehman427` with **no Co-Authored-By or other
  Claude trailer**. Do not push; the owner pushes.
- Any schema change is the next `db/changes/0NN_*.sql`, mirrored into
  `db/petapp.sql` in the same commit (pg_dump order), applied to
  `petapp_dev`, then `./db/verify.sh`.
- Tests first for every behaviour change; authorization in the API on every
  request; one error envelope; one transaction per multi-row write.
- Demo accounts use `leashdemo123`. `STAFF_PASSWORD` for u21–u23 is in the
  root `.env.local` — use it for a walk, never print it. On this PC psql and
  pg_dump are in `C:\Program Files\PostgreSQL\19\bin`, not on PATH (user
  `leash`, password `devonly`).
- If something the client asked for is ambiguous, ask before building it.
- At the end: report what changed, what differs from the reference, and what
  still waits on the client.
