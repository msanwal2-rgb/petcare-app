-- ──────────────────────────────────────────────────────────────────────────
-- 010 — erasure, resumable and verified (GDPR_PLAN.md Phase 3; G1, G2, G3).
--
-- Deleting an account used to be one UPDATE of the users row: the person's
-- pets, health records, messages, reviews, booking notes and adoption answers
-- all stayed. Erasure is now a durable job, worked through in ordered steps:
--
--   erasure_jobs    one per request. Written in the SAME transaction that
--                   restricts the account (status restricted_for_erasure,
--                   sessions revoked), so a request is never accepted without
--                   the job that carries it out. "dueAt" is when work may
--                   start: now, or 7 days later if the person chose a window
--                   (D1). Claimed by the erasure worker under a lease, with
--                   FOR UPDATE SKIP LOCKED, like the notification outbox.
--   erasure_steps   one per step of the job, in order. Each step changes at
--                   most 1,000 rows per transaction and only rows that still
--                   hold the data, so a crash, a re-run or a second worker
--                   continues where the last one stopped. There is no
--                   "last key": the predicate is the bookmark.
--
-- A job is "completed" only after every step, the external ones (Stripe) and
-- the final verification have succeeded. A provider outage leaves it
-- "pending_external", never "completed".
--
-- The rows themselves are the record that an erasure happened (Art. 5(2)) and
-- hold no personal data beyond ids once done: "notifyEmail", the address the
-- confirmation goes to, is cleared as soon as it is sent or the job is
-- cancelled. "lastError" never quotes the data being erased.
--
-- No foreign key onto users, as with the logs (006): the users row is
-- scrubbed, never deleted, but a record of an erasure must not depend on it.
--
-- Data fix (G3): audit summaries named the target by email ("Suspended
-- alice@example.com"), in a log kept for years. They now name the account by
-- id, which the console resolves to whatever the account is called now — so
-- an erased person reads "Deleted account". Existing rows are rewritten the
-- same way here; nothing else in them changes.
-- ──────────────────────────────────────────────────────────────────────────
SET client_encoding = 'UTF8';

BEGIN;

DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM schema_version WHERE script = '010_erasure')
  THEN RAISE EXCEPTION 'Already applied on this database'; END IF;
END $$;

CREATE TABLE erasure_jobs (
  id text NOT NULL,
  "userId" text NOT NULL,
  source text NOT NULL,
  "requestedBy" text NOT NULL,
  "requestedAt" timestamp with time zone NOT NULL,
  "dueAt" timestamp with time zone NOT NULL,
  status text DEFAULT 'scheduled'::text NOT NULL,
  "priorStatus" text NOT NULL,
  "notifyEmail" text,
  attempts integer DEFAULT 0 NOT NULL,
  "nextAttemptAt" timestamp with time zone NOT NULL,
  "lockedAt" timestamp with time zone,
  "lastError" text,
  "completedAt" timestamp with time zone,
  "cancelledAt" timestamp with time zone
);

ALTER TABLE ONLY erasure_jobs
  ADD CONSTRAINT erasure_jobs_pkey PRIMARY KEY (id);

-- At most one live job per person: a second request while one is scheduled
-- or running is the same request.
CREATE UNIQUE INDEX "erasure_jobs_open_userId_key"
  ON erasure_jobs ("userId")
  WHERE status = ANY (ARRAY['scheduled'::text, 'running'::text, 'pending_external'::text]);

-- The console's history for one account.
CREATE INDEX "erasure_jobs_userId_idx" ON erasure_jobs ("userId");

-- What the worker scans: only jobs still owed, soonest first.
CREATE INDEX erasure_jobs_due_idx
  ON erasure_jobs ("nextAttemptAt")
  WHERE status = ANY (ARRAY['scheduled'::text, 'running'::text, 'pending_external'::text]);

CREATE TABLE erasure_steps (
  "jobId" text NOT NULL,
  step text NOT NULL,
  "position" integer NOT NULL,
  status text DEFAULT 'pending'::text NOT NULL,
  "rowsDone" integer DEFAULT 0 NOT NULL,
  attempts integer DEFAULT 0 NOT NULL,
  "lastError" text,
  "doneAt" timestamp with time zone
);

ALTER TABLE ONLY erasure_steps
  ADD CONSTRAINT erasure_steps_pkey PRIMARY KEY ("jobId", step);

ALTER TABLE ONLY erasure_steps
  ADD CONSTRAINT "erasure_steps_jobId_fkey"
  FOREIGN KEY ("jobId") REFERENCES erasure_jobs(id)
  ON UPDATE CASCADE ON DELETE CASCADE;

-- ── G3: audit summaries without emails ───────────────────────────────────

-- The account each row is about, where it can be told: the target itself, the
-- subscription's or profile's owner. Anything else becomes "an account".
WITH about AS (
  SELECT a.id,
         CASE a."targetType"
           WHEN 'user' THEN a."targetId"
           WHEN 'subscription' THEN (SELECT s."userId" FROM subscriptions s WHERE s.id = a."targetId")
           WHEN 'caretaker_profile' THEN (SELECT c."userId" FROM caretaker_profiles c WHERE c.id = a."targetId")
           WHEN 'vet_profile' THEN (SELECT v."userId" FROM vet_profiles v WHERE v.id = a."targetId")
           WHEN 'shelter_profile' THEN (SELECT p."userId" FROM shelter_profiles p WHERE p.id = a."targetId")
         END AS user_id
  FROM admin_audit_log a
  WHERE a.summary ~ '[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}'
)
UPDATE admin_audit_log a SET summary = regexp_replace(
         regexp_replace(a.summary, '^Deleted the account formerly at ', 'Deleted '),
         '[A-Za-z0-9._%+-]+@[A-Za-z0-9.-]+\.[A-Za-z]{2,}',
         COALESCE('account ' || about.user_id, 'an account'), 'g')
FROM about
WHERE a.id = about.id;

INSERT INTO schema_version (script) VALUES ('010_erasure');
COMMIT;
