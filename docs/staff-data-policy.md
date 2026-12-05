# Leash — staff data-handling policy

> **DRAFT — PENDING REVIEW by the client and the lawyer.** Written by the development team on 2026-12-05
> (GDPR_PLAN.md Phase 6; U9). It describes what the software enforces and asks for the rules it cannot
> enforce. Everyone with a staff role, or with access to a server or a database, reads it and confirms in
> writing before they get that access. **[Owner]** marks a decision for the client.

## 1. Why

Staff can see more about people than anyone else: names, emails, phone numbers, where they live, their
pets, their bookings, payments, privacy requests. Each look is a use of their personal data and needs a
reason (GDPR Art. 5(1)(b), 5(1)(c), 32). Leash records every look in the admin console (§4), so that a
person who asks, a lawyer or an authority can be told who saw what.

## 2. Accounts

- **One named account per person.** No shared logins, no "support@" account used by several people.
  Staff access is granted to a person's own Leash account by an admin (Admin → Users → staff roles).
- **The least role that does the job** (the console checks it on every request):

  | Role | Sees | For |
  |---|---|---|
  | `support` | accounts, professionals and their verification, account deletions | helping people, checking providers |
  | `finance` | payments, refunds, memberships | money questions |
  | `privacy` | the privacy request register, terms acceptances and consents | answering requests about people's data |
  | `ops` | the overview; monitoring through admin | running the service |
  | `admin` | everything, including the audit log and the staff access records | the owner and at most one deputy |

- **Leaving or changing job: remove the staff roles the same day** (Admin → Users → staff roles), then
  **Sign out everywhere**. The change is in the audit log.
- **Passwords:** long, unique to Leash, in a password manager. Never reused. **[Owner — the console has
  no second factor (two-step sign-in) today; decide whether staff must sign in with Google, whose account
  can enforce it, or whether a second factor is built before go-live.]**
- Sign out on shared or public computers. Lock the screen when away.

## 3. Looking at people's data

- **Open a person's data only for a task you have**: a question they asked, a booking problem, a payment,
  a privacy request, a check on a provider. Not out of curiosity, not to look up someone you know, a
  colleague or a public figure.
- Use the narrowest screen: a search by a specific detail rather than browsing lists.
- **Do not take data out of the console**: no screenshots, no copying into spreadsheets, notes, chat or
  personal email. Where something must be passed on, pass the account id (`u…`) or the request id, not the
  person's details.
- The one sanctioned way out is the **privacy request download** (Admin → Privacy → a verified access
  request → download), sent only to the person it is about, through the channel they used. It is recorded
  twice: in the audit log and in the staff access records. Delete your copy once it is sent.
- **[Owner — U9]** List here every place staff keep customer data outside the app today (a support
  mailbox, a spreadsheet of providers, a shared drive), who can open it and how long it is kept. Each one
  needs a retention period and goes into `docs/personal-data.md` (`staff-exports`).

## 4. What is recorded

- **Every screen in the admin console that shows a person's data** writes a staff access record: who,
  which screen, every account the screen showed, when (`staff_access_log`, Phase 6). A search records the
  accounts it returned, not what was typed. Records are kept 6 years and cannot be changed or deleted by
  anyone, admin included.
- **Every change** a member of staff makes is in the audit log, also kept 6 years.
- **Admins review the records**: [Owner — e.g. monthly, a look at the busiest staff accounts and anything
  outside working hours; the SQL is in `docs/breach-runbook.md`, Step 3]. A person who asks who has looked
  at their data is answered from these records **[Lawyer — what the answer contains:
  lawyer-review-checklist.md]**.

## 5. Servers and databases

The app records what happens in the console. **It cannot record what is done directly on a server or in
the database**, so direct access is the exception:

- **Who has database credentials** — production and the review server: **[Owner — U9: list the people.]**
  Keep it to the people who deploy and fix the system. Each has their own database login where the host
  allows it; the application's own login is used only by the application.
- Direct queries on production are for fixing faults and for the breach procedure only. Read-only where
  possible. Never `SELECT` people's data "to have a look"; never export a table to a file on a laptop.
- **The review server holds demo data only.** Real people's data is never copied to it, to a developer's
  PC, or into a test.
- A backup is only restored on a server, never on a laptop, and goes through the restore gate
  (deploy/README.md, "Restoring a backup").
- Laptops used for Leash: full-disk encryption on, screen lock on, operating system updated.
- **Access from outside the EU/EEA** is a transfer of personal data and needs the lawyer's sign-off first
  (`docs/processors.md`, row 7; U5).

## 6. Something wrong

If you see — or cause — something that may have exposed people's data (an email to the wrong person, a
screen showing someone else's booking, a lost laptop, a login you do not recognise), **tell the breach
lead at once, by phone** (`docs/breach-runbook.md` §0). Do not try to fix it quietly, and do not delete
anything. Reporting a mistake promptly is never held against you; hiding one is.

## 7. Confirmation

> I have read the Leash staff data-handling policy and will follow it.
>
> Name: ______________________  Role(s): ______________________  Date: ____________

Kept with the person's employment or contractor records **[Owner]**.
