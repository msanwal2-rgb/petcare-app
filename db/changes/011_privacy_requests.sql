-- ──────────────────────────────────────────────────────────────────────────
-- 011 — the privacy rights workflow (GDPR_PLAN.md Phase 4; G4, G12).
--
--   privacy_requests  the register: every data-subject request, whatever the
--                     channel — the person's own (self_service) or one staff
--                     record from an email, a call or a letter. "dueAt" is
--                     one calendar month after "receivedAt" (Art. 12(3)),
--                     moved once, by up to two more months, with a reason
--                     ("extendedAt", "extensionReason"). Kept 3 years after it
--                     is answered (D15), to show how it was answered.
--
--                     An access or portability request is answered with a
--                     download the person fetches from their account until
--                     "availableUntil" (7 days). The file is generated when
--                     it is downloaded and never stored: a copy of everything
--                     about a person, sitting in a table or a folder, is the
--                     most valuable thing to steal, and nothing needs it.
--
-- users gains three columns:
--   "pendingEmail"   a new address waiting for its confirmation link (G12).
--                    The current address stays in force until the link is
--                    used; the old address is told when it changes.
--   "restrictedAt"   Art. 18: set by staff when a restriction request is
--                    accepted. The person is left out of processing that is
--                    not needed to serve them (today the admin business
--                    leaderboards, P14) until it is lifted.
--   "objectedTo"     Art. 21: the purposes (P11–P14) an objection was upheld
--                    for. The person is left out of those from then on.
--
-- No foreign key from privacy_requests onto users, as with the logs (006):
-- the request must outlive anything that happens to the account.
-- ──────────────────────────────────────────────────────────────────────────
SET client_encoding = 'UTF8';

BEGIN;

DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM schema_version WHERE script = '011_privacy_requests')
  THEN RAISE EXCEPTION 'Already applied on this database'; END IF;
END $$;

CREATE TABLE privacy_requests (
  id text NOT NULL,
  "userId" text,
  "contactEmail" text DEFAULT ''::text NOT NULL,
  type text NOT NULL,
  channel text NOT NULL,
  details text DEFAULT ''::text NOT NULL,
  "receivedAt" timestamp with time zone NOT NULL,
  "identityStatus" text DEFAULT 'unverified'::text NOT NULL,
  "dueAt" timestamp with time zone NOT NULL,
  "extendedAt" timestamp with time zone,
  "extensionReason" text DEFAULT ''::text NOT NULL,
  "assignedTo" text,
  status text DEFAULT 'open'::text NOT NULL,
  "respondedAt" timestamp with time zone,
  outcome text DEFAULT ''::text NOT NULL,
  "availableUntil" timestamp with time zone,
  "downloadedAt" timestamp with time zone,
  "createdBy" text NOT NULL,
  "createdAt" timestamp with time zone NOT NULL
);

ALTER TABLE ONLY privacy_requests
  ADD CONSTRAINT privacy_requests_pkey PRIMARY KEY (id);

-- "Your data": one person's requests, newest first.
CREATE INDEX "privacy_requests_userId_idx" ON privacy_requests ("userId", "receivedAt" DESC);

-- The register's first screen: what is still owed, the most overdue first.
CREATE INDEX "privacy_requests_open_dueAt_idx" ON privacy_requests ("dueAt") WHERE status = 'open'::text;

ALTER TABLE users ADD COLUMN "pendingEmail" text;
ALTER TABLE users ADD COLUMN "restrictedAt" timestamp with time zone;
ALTER TABLE users ADD COLUMN "objectedTo" text[] DEFAULT '{}'::text[] NOT NULL;

INSERT INTO schema_version (script) VALUES ('011_privacy_requests');
COMMIT;
