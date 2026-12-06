-- ──────────────────────────────────────────────────────────────────────────
-- 015 — indexes for finding one person's messages and reviews
--       (GDPR_PLAN.md Phase 7, the load run).
--
--   messages ("fromUserId")   the messages a person sent
--   reviews  ("fromUserId")   the reviews a person wrote
--
-- A copy of a person's data (Art. 15/20) and an erasure both look these up
-- by the person, and until now only "bookingId" and "toUserId" had an index:
-- each lookup read the whole table. On the Phase 7 load database (930,000
-- messages) one ordinary person's erasure read the messages table 5 times —
-- about 2 million rows for a person with 90 messages, growing with everybody
-- else's messages, not theirs — and their copy 4 times. With these: the
-- erasure none, the copy once ("messages received", which the planner still
-- answers with one pass; ~140 ms at that size). STATUS.md, "GDPR Phase 7",
-- has the before and after.
--
-- Plain tables. CREATE INDEX takes a write lock while it builds: on a server
-- whose messages table is already large, build them first by hand with
-- CREATE INDEX CONCURRENTLY under the same names, then run this script,
-- which skips an index that already exists.
-- ──────────────────────────────────────────────────────────────────────────
SET client_encoding = 'UTF8';

BEGIN;

DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM schema_version WHERE script = '015_privacy_lookup_indexes')
  THEN RAISE EXCEPTION 'Already applied on this database'; END IF;
END $$;

CREATE INDEX IF NOT EXISTS "messages_fromUserId_idx" ON public.messages USING btree ("fromUserId");
CREATE INDEX IF NOT EXISTS "reviews_fromUserId_idx" ON public.reviews USING btree ("fromUserId");

INSERT INTO schema_version (script) VALUES ('015_privacy_lookup_indexes');
COMMIT;
