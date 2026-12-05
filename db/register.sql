-- ──────────────────────────────────────────────────────────────────────────
-- register.sql — THE DELETED-ACCOUNTS REGISTER (GDPR_PLAN.md Phase 5)
--
-- A database of its own, never the main one: restoring the main database to
-- an older point must not also roll back the list of accounts that were
-- erased after it. The API's restore gate compares the two at every start
-- and refuses to start while an erased account is back.
--
--   createdb petapp_register
--   ConnectionStrings__Register=Host=...;Database=petapp_register;...
--
-- The API creates this table itself at start (PostgresDeletionRegister.Schema,
-- which this file copies), so a new server needs only the empty database and
-- a login that owns it. Back it up on its own schedule, separately from the
-- main database.
--
-- One row per account whose erasure has started. No email, name or other
-- personal data: the id, when, the erasure job, and — only while the payment
-- provider has still to forget the customer — the provider's reference.
-- Kept for the backup window (D14, 35 days) plus 30 days; an id tied to
-- finance records Leash keeps (D3) stays, reduced to the id and the date.
-- ──────────────────────────────────────────────────────────────────────────

CREATE TABLE IF NOT EXISTS erased_accounts (
  "userId" text PRIMARY KEY,
  "erasedAt" timestamp with time zone NOT NULL,
  "jobId" text,
  "providerRef" text,
  "financeHold" boolean DEFAULT false NOT NULL
);
CREATE INDEX IF NOT EXISTS "erased_accounts_erasedAt_idx" ON erased_accounts ("erasedAt");
