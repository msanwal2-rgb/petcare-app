-- ──────────────────────────────────────────────────────────────────────────
-- 012 — retention, minimization and the restore gate (GDPR_PLAN.md Phase 5;
-- B6, D6–D10, D14, D17; G8, G9, G10, G16, G17).
--
--   retention_runs   one row per run of the retention job: when, how it
--                    ended, and how many rows each rule changed. Counts and
--                    rule names only — nothing about anybody. Kept 12 months.
--
-- users gains one column:
--   "inactivityWarnedAt"  when an account unused for 3 years was told it
--                         would be deleted in 30 days (D8). Signing in after
--                         it is what keeps the account; nothing clears it.
--
-- Indexes for the retention rules that select by age on tables that had no
-- index on it: notifications, refresh and verification tokens, webhook events.
--
-- D17 — owner coordinates are kept to two decimal places, about 1 km. The
-- API rounds every new value; this rounds the ones already stored.
--
-- Not here: the deleted-accounts register. It lives in a database of its own
-- (ConnectionStrings:Register), so that restoring this one cannot roll it
-- back; the API creates its one table there (db/register.sql).
-- ──────────────────────────────────────────────────────────────────────────
SET client_encoding = 'UTF8';

BEGIN;

DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM schema_version WHERE script = '012_retention')
  THEN RAISE EXCEPTION 'Already applied on this database'; END IF;
END $$;

CREATE TABLE retention_runs (
  id text NOT NULL,
  "startedAt" timestamp with time zone NOT NULL,
  "finishedAt" timestamp with time zone,
  status text NOT NULL,
  counts jsonb DEFAULT '{}'::jsonb NOT NULL,
  error text
);

ALTER TABLE ONLY retention_runs
  ADD CONSTRAINT retention_runs_pkey PRIMARY KEY (id);

-- The admin view: the latest runs first.
CREATE INDEX "retention_runs_startedAt_idx" ON retention_runs ("startedAt" DESC);

ALTER TABLE users ADD COLUMN "inactivityWarnedAt" timestamp with time zone;

CREATE INDEX "notifications_createdAt_idx" ON notifications ("createdAt");
CREATE INDEX "refresh_tokens_expiresAt_idx" ON refresh_tokens ("expiresAt");
CREATE INDEX "verification_tokens_expiresAt_idx" ON verification_tokens ("expiresAt");
CREATE INDEX "webhook_events_receivedAt_idx" ON webhook_events ("receivedAt");

UPDATE users
SET lat = round(lat::numeric, 2)::double precision,
    lng = round(lng::numeric, 2)::double precision
WHERE lat <> round(lat::numeric, 2)::double precision
   OR lng <> round(lng::numeric, 2)::double precision;

INSERT INTO schema_version (script) VALUES ('012_retention');
COMMIT;
