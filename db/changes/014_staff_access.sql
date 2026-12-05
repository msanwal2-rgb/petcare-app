-- ──────────────────────────────────────────────────────────────────────────
-- 014 — staff access records (GDPR_PLAN.md Phase 6; G13).
--
--   staff_access_log   one row each time a member of staff opens personal
--                      data in the admin console: who ("actorUserId"), whose
--                      ("subjectUserIds" — every account the screen showed),
--                      what ("what": the screen), when. A list records the
--                      accounts on the page it returned. "filters" holds the
--                      filters used — enum values and ids, never typed words:
--                      a search box is recorded as "q": true, not its text.
--
-- Its own table rather than admin_audit_log rows: reads outnumber actions
-- many times over, every audit row is mirrored into the activity log, and an
-- erasure rewrites audit rows — an access record is never rewritten.
--
-- Append-only: the trigger refuses every UPDATE, and any DELETE of a row
-- younger than 6 years — the retention period of the audit log it sits
-- beside (B6, the lawyer to confirm). Only the retention job deletes, and
-- only rows past it. TRUNCATE (the test suite's reset) is not a row event.
-- ──────────────────────────────────────────────────────────────────────────
SET client_encoding = 'UTF8';

BEGIN;

DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM schema_version WHERE script = '014_staff_access')
  THEN RAISE EXCEPTION 'Already applied on this database'; END IF;
END $$;

CREATE TABLE staff_access_log (
  id text NOT NULL,
  "actorUserId" text NOT NULL,
  what text NOT NULL,
  "subjectUserIds" text[] DEFAULT '{}'::text[] NOT NULL,
  "targetId" text DEFAULT ''::text NOT NULL,
  filters jsonb,
  "rowCount" integer DEFAULT 0 NOT NULL,
  "createdAt" timestamp with time zone NOT NULL,
  seq bigint NOT NULL
);

ALTER TABLE staff_access_log ALTER COLUMN seq ADD GENERATED ALWAYS AS IDENTITY (
    SEQUENCE NAME staff_access_log_seq_seq
    START WITH 1
    INCREMENT BY 1
    NO MINVALUE
    NO MAXVALUE
    CACHE 1
);

ALTER TABLE ONLY staff_access_log
  ADD CONSTRAINT staff_access_log_pkey PRIMARY KEY (id);

-- "Who opened this person's data?" (the admin user page).
CREATE INDEX "staff_access_log_subjectUserIds_idx" ON staff_access_log USING gin ("subjectUserIds");
-- "What did this member of staff open?"
CREATE INDEX "staff_access_log_actorUserId_createdAt_idx" ON staff_access_log ("actorUserId", "createdAt" DESC);
-- The retention job.
CREATE INDEX "staff_access_log_createdAt_idx" ON staff_access_log ("createdAt");

CREATE FUNCTION leash_staff_access_log_append_only() RETURNS trigger
    LANGUAGE plpgsql
    AS $$
BEGIN
  IF TG_OP = 'UPDATE' THEN
    RAISE EXCEPTION 'staff access records cannot be changed'
      USING ERRCODE = 'restrict_violation';
  END IF;
  IF OLD."createdAt" > now() - interval '6 years' THEN
    RAISE EXCEPTION 'staff access record % is inside its retention period and cannot be deleted', OLD.id
      USING ERRCODE = 'restrict_violation';
  END IF;
  RETURN OLD;
END
$$;

CREATE TRIGGER staff_access_log_append_only BEFORE DELETE OR UPDATE ON staff_access_log
  FOR EACH ROW EXECUTE FUNCTION leash_staff_access_log_append_only();

INSERT INTO schema_version (script) VALUES ('014_staff_access');
COMMIT;
