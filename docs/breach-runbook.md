# Leash — personal data breach runbook

> **DRAFT — PENDING LEGAL REVIEW.** Written by the development team on 2026-12-05 (GDPR_PLAN.md Phase 6,
> G19). The steps are what the software makes possible; the legal thresholds are summarised from GDPR
> Art. 33–34 and must be confirmed by the client's lawyer, who also names the supervisory authority to
> notify. **[Owner]** marks a name, number or decision only the client can fill in.

## 0. Before anything happens — fill in now

| | |
|---|---|
| Breach lead (decides, owns the clock) | [Owner — name, phone] |
| Deputy, when the lead cannot be reached within 2 hours | [Owner] |
| Technical lead (contains, investigates) | [Owner] |
| Lawyer / DPO, if one is appointed | [Owner — name, phone, email] |
| Supervisory authority and its online breach form | [Lawyer — the lead authority depends on where Leash is established] |
| Hosting provider's security contact | [Owner — U1] |
| Stripe / Resend security contacts | [Owner] |
| Where the breach register is kept | [Owner — **outside this repository**, access limited to the people above] |
| Where incident evidence is kept | [Owner — same rule] |

Print this page or keep it where it can be read when the servers are down.

## 1. What counts as a breach

A **personal data breach** is a breach of security leading to the accidental or unlawful destruction, loss,
alteration, unauthorised disclosure of, or access to, personal data (Art. 4(12)). Three kinds:

- **Confidentiality** — someone saw what they should not: a leaked database dump or backup, a staff
  account used to browse people's data, a bug showing one person's booking to another, an email sent to
  the wrong address, a laptop with an export lost.
- **Integrity** — data changed without authority: records edited through a compromised account.
- **Availability** — data lost or unreachable: a deleted database with no working backup, ransomware.

**It does not need to be an attack.** A misdirected email, a wrong permission check or a lost file are
breaches too. **When in doubt, start the clock and record it** — a breach that turns out not to need
notifying is still recorded (Art. 33(5)).

## 2. The clock

| When | What | Article |
|---|---|---|
| **T0** | Leash is **aware**: has a reasonable degree of certainty that a security incident has compromised personal data. A first report is not yet awareness; a short investigation to establish it is allowed, but must start at once | Art. 33(1); EDPB Guidelines 9/2022 |
| **≤ T0 + 72 h** | **Notify the supervisory authority**, unless the breach is **unlikely to result in a risk** to people's rights and freedoms. If not all facts are known, notify what is known and add the rest in phases. Later than 72 h: give the reasons for the delay | Art. 33(1), 33(4) |
| **Without undue delay** | **Tell the people affected** if the breach is **likely to result in a high risk** to them — unless an exception applies (§5) | Art. 34 |
| **Always** | **Record it in the breach register** — facts, effects, what was done — notified or not | Art. 33(5) |
| Processor → Leash | A processor (host, Resend, Stripe) must tell Leash without undue delay after becoming aware; Leash's clock then runs | Art. 33(2) |

## 3. The steps

### Step 1 — Report (anyone, at once)

Anyone at Leash who suspects a breach tells the breach lead **immediately**, by phone, and writes down:
what they saw, when, where, and who else knows. They do not investigate on their own, delete anything or
tell people outside Leash.

The breach lead opens an entry in the register (§7) with the time of the report, and decides when T0 is.

### Step 2 — Contain (technical lead, within hours)

Stop it getting worse. Pick what applies; record each action and its time in the register.

| Situation | Action in Leash |
|---|---|
| A staff or user account is being misused | Admin → Users → the account → **Suspend** (signs it out of every device and refuses new sign-ins). Or **Sign out everywhere** if the account is still trusted |
| Many accounts may be compromised | Sign everyone out: `UPDATE users SET "sessionsValidFrom" = now();` and `DELETE FROM refresh_tokens;` (mobile app tokens) in one transaction. People sign in again; nothing else is lost |
| A password database or a backup has leaked | Sign everyone out as above. Passwords are hashed, so they cannot be read directly, but tell people to change a reused password (Art. 34 assessment, §5) |
| A secret has leaked (connection string, Stripe key, webhook secret, Resend key, Google client secret) | Rotate it at the provider first, then in `appsettings.Production.json` or the environment, then restart the API |
| The database password or server access has leaked | Change the database password and the server's credentials; check the host's access logs; consider a fresh server |
| A bug is exposing data | Turn the feature off, or put the site in maintenance (Admin → Settings → maintenance banner; stop the site in IIS if needed). Fix, test, redeploy |
| The review server is exposed through a quick tunnel | Stop `cloudflared`. The review server holds demo data only — check that it still does |
| Email went to the wrong people | Ask the recipients to delete it and confirm; Resend cannot recall sent mail |
| A processor reports a breach | Get their report in writing: what data, whose, when, what they have done |

**Keep the evidence.** Logs that answer "who saw what, when" are deleted on a schedule; stop that before
it deletes the incident:

- **Retention job**: set `Privacy__Retention__Enabled=false` and restart. (It deletes activity, audit and
  staff access records past their periods — 12 months at the shortest — so this matters only for an old
  breach, but it costs nothing.)
- **The API request log** keeps 30 days and **the error log** 90 days (the telemetry maintenance job):
  set `Telemetry__Maintenance__Enabled=false` and restart to keep everything from now on.
- Copy the relevant rows to the evidence store (§0) — only the rows needed, never a whole database.
- Do not restore a backup over the evidence. If a restore is needed, restore into a new database.

Turn the jobs back on when the investigation is closed, and say so in the register.

### Step 3 — Investigate (technical lead, alongside Step 2)

Leash's own records answer most questions. All of them are admin-only.

| Question | Where | How |
|---|---|---|
| What did a member of staff open? | **Staff access records** (`staff_access_log`, Phase 6) | `GET /api/v1/admin/access-log?actorUserId=…`, or the SQL below. Every admin screen showing a person's data writes one record: who, which screen, every account shown, when. Kept 6 years |
| Whose data was opened, by whom? | Staff access records | Admin → Users → the person → "Who opened this person's data"; or `?subjectUserId=…` |
| What did staff change? | **Audit log** (`admin_audit_log`) | Admin → Audit, filter by actor. Kept 6 years |
| What did an account do in the app? | **Activity log** (`activity_events`) | Admin → Activity, filter by user. 12 months for sign-ins, 24 for the rest; IP for 90 days |
| Which requests came from an account or an address? | **API request log** (`api_requests`) | Admin → Requests, filter by user or IP. 30 days |
| Did something fail in a way that exposed data? | **Error log** (`error_events`) | Admin → Errors. 90 days, scrubbed |
| Sign-in attempts, password resets | Activity log, category `auth` | Admin → Activity → category auth |
| Direct database access | **Not recorded by the app.** The host's and PostgreSQL's own logs, if enabled (deploy/README.md, "Server logs") | `docs/staff-data-policy.md` limits who has it |

Useful SQL (read-only; run on a copy if possible):

```sql
-- Everything a member of staff opened in a window, with how many people each screen showed
SELECT "createdAt", what, "targetId", cardinality("subjectUserIds") AS people, filters
FROM staff_access_log
WHERE "actorUserId" = 'u…' AND "createdAt" BETWEEN '2026-…' AND '2026-…'
ORDER BY "createdAt";

-- Every distinct person a member of staff saw in that window: the people possibly affected
SELECT DISTINCT unnest("subjectUserIds") AS user_id
FROM staff_access_log
WHERE "actorUserId" = 'u…' AND "createdAt" BETWEEN '2026-…' AND '2026-…';

-- Unusual volume: staff members who opened the most accounts per day
SELECT "actorUserId", date_trunc('day', "createdAt") AS day, count(*) AS screens,
       count(DISTINCT s) AS people
FROM staff_access_log, unnest("subjectUserIds") s
GROUP BY 1, 2 ORDER BY people DESC LIMIT 20;
```

Establish: **what** data (which tables and columns — `docs/personal-data.md` says what each holds),
**whose** (how many people, which kinds — owners, providers, guests, applicants, staff), **since when**,
**whether it is still happening**, and **whether the data was readable** (encrypted backup with the key
safe, hashed passwords).

### Step 4 — Assess the risk (breach lead with the lawyer)

Fill in the assessment (§6). It decides two things:

- **Risk to people?** If the breach is *unlikely* to result in a risk to their rights and freedoms, the
  authority need not be notified — record why in the register.
- **High risk?** If *likely*, tell the people affected (§5).

The lawyer decides; the assessment is the evidence for the decision.

### Step 5 — Notify the supervisory authority (breach lead, ≤ 72 h from T0)

Use the authority's own form (§0). Art. 33(3) asks for at least:

- the nature of the breach, including where possible the categories and approximate number of people and
  of records concerned;
- the name and contact details of the DPO or other contact point;
- the likely consequences;
- the measures taken or proposed, including to mitigate possible adverse effects.

What is not known yet is sent later (Art. 33(4)). Record the submission, its reference and every
follow-up in the register.

### Step 6 — Tell the people affected (when the risk is high)

In clear and plain language, at least (Art. 34(2)):

- what happened;
- the name and contact details of the contact point;
- the likely consequences;
- what Leash has done and proposes to do, and **what they can do** (change a password, watch for
  phishing emails that quote a booking, contact their bank).

**Exceptions** (Art. 34(3)) — not needed if: the data was made unintelligible to anyone not authorised
(e.g. encrypted, key not compromised); later measures mean the high risk is no longer likely; or it would
involve disproportionate effort, in which case a public communication is made instead. The lawyer
decides whether one applies.

**How:** an email to each person through the normal email service (Resend), or, if email is affected,
a notice on the site and in the app. The list of people comes from Step 3. Keep the list and a copy of
the message in the evidence store.

### Step 7 — Close and learn

- Record the root cause, every action and every decision in the register.
- Fix the cause; add a test that would have caught it.
- Turn the retention and telemetry jobs back on (Step 2).
- Review this runbook: what was slow, what was missing.
- A breach caused by a processor: review its row in `docs/processors.md`.

## 4. Who is told what, inside Leash

Only the people in §0 know the details until the lawyer says otherwise. Staff who need to act are told
what to do, not the whole story. Nothing goes on social media or to the press except through the breach
lead.

## 5. Telling people affected — a starting text

> **Subject:** About your Leash account — [what happened in five words]
>
> On [date] we found that [what happened, in one sentence a person can follow]. It affected [what
> information — e.g. your name, email and the bookings you made between … and …]. [It did not include
> your password / card details: Leash never stores card numbers.]
>
> What this may mean for you: [likely consequences — e.g. emails pretending to be from Leash that mention
> a real booking].
>
> What we have done: [measures].
>
> What you can do: [concrete steps].
>
> If you have questions, contact [contact point]. You can also complain to [supervisory authority].

[Lawyer to review before any use.]

## 6. Risk assessment — template

Copy into the register entry. One per breach; update it as facts arrive.

| | |
|---|---|
| Breach reference | B-YYYY-NN |
| Type | confidentiality / integrity / availability (one or more) |
| Data affected | Which tables or kinds of data (`docs/personal-data.md`) |
| Special or sensitive data? | Art. 9 (none by design); Art. 10 (caretaker background-check status — U4); a person's own health mentioned in free text; location (addresses, coordinates); adoption household answers; financial (payments — Leash holds no card numbers) |
| People affected | Number (or best estimate) and kinds: owners, guests, caretakers, vets, shelters, applicants, staff, other people named in text |
| Children? | Leash is for adults (18+); adoption answers count children, unnamed |
| Records affected | Number |
| Ease of identification | Direct (name, email) / indirect (ids, IPs) / not identifiable |
| Was the data readable? | Encrypted with the key safe? Hashed? |
| Who has it now | Unknown attacker / a known recipient who confirmed deletion / a member of staff / nobody (lost) |
| Duration | From … to … |
| Likely consequences for people | e.g. phishing, fraud, discrimination, loss of control, distress, physical risk (an address of a person living alone; when a home is empty because a caretaker is booked) |
| Severity | low / medium / high — and why |
| Likelihood | unlikely / possible / likely — and why |
| Mitigation done | |
| **Risk to people?** | **unlikely** (no authority notification; reason recorded) / **risk** (notify the authority) |
| **High risk?** | **no** / **yes** (tell the people affected, unless an Art. 34(3) exception applies — which, and why) |
| Decided by, when | |

A note on Leash's data: **a booking reveals when a home is empty and where a key is**. A breach exposing
upcoming bookings with addresses can mean a physical risk, not only a privacy one. Weigh it as such.

## 7. The breach register — template

Kept **outside this repository** (§0), as a document or spreadsheet only the people in §0 can open. Hold
as little personal data in it as possible: counts and kinds of people, not lists of names — a list of
affected accounts, when needed, goes in the evidence store with a pointer here.

| Field | |
|---|---|
| Reference | B-YYYY-NN |
| Reported (when, by whom, how) | |
| T0 — aware (when, and why then) | |
| Summary | What happened, in plain words |
| Risk assessment | §6, attached |
| Containment actions | Each with its time and who did it |
| Authority notified? | No (why) / Yes — when, reference, follow-ups |
| People told? | No (why, or which exception) / Yes — when, how, how many |
| Processor involved? | Which; when they told Leash |
| Root cause | |
| Fixes | Including the test added |
| Jobs paused and resumed | When |
| Closed | When, by whom |

## 8. Tabletop exercise — the drill

Run it with the client **before go-live**, then once a year (GDPR_PLAN.md Phase 6 acceptance). About an
hour around a table, no systems touched. One person reads the scenario in stages; the team says what
they do and the facilitator writes the times.

**Scenario — a support login used by someone else.**

1. *09:10, Monday.* A support staff member says their account shows them signed in from a device they
   do not recognise. — Who is told? Is this T0?
2. *09:40.* Admin → Users shows the account active; the staff access records for that account show 240
   screens opened overnight, 1,900 distinct people, mostly the user search and account pages. — Contain:
   what, by whom, how long does it take? Which evidence is kept, and how?
3. *11:00.* The screens a support account opens show names, emails, phone numbers, home city and
   approximate location, account status and recent orders. — Fill in the risk assessment. Notify the authority? Tell the people?
   Which people, and how is the list made?
4. *Day 2, 10:00.* The staff member admits the password was reused on a site that was breached. — What
   changes so this cannot happen again?

| Measure | Target | Recorded |
|---|---|---|
| Report → breach lead reached | 1 hour | |
| Breach lead reached → account suspended | 1 hour | |
| Evidence preserved (jobs paused, rows copied) | same day | |
| List of people affected produced | 1 day | |
| Risk assessment complete | 2 days | |
| Decision on notifying the authority | inside 72 h | |
| Draft message to people approved | inside 72 h | |
| Gaps found in this runbook | — | |

Record the date, who took part, the times, and what was changed afterwards, in the register as an
exercise entry (marked **EXERCISE**).
