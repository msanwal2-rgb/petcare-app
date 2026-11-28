-- ──────────────────────────────────────────────────────────────────────────
-- 007 — createdAt indexes for the monitoring Overview's business section
-- (STATUS §3-MON, Phase 4).
--
-- The Overview counts bookings and visits, completed care and Leash's
-- takings by WHEN THEY WERE BOOKED (createdAt) inside a window. Before this,
-- bookings and vet_appointments had no index on createdAt, and payments only
-- (userId, createdAt), which a filter on time alone cannot use — so every
-- one of the endpoint's reads was a full scan.
--
-- Measured on a scratch database (1M bookings, 1M visits, 500k payments over
-- two years, rows in time order as real ones arrive), 30-day window:
--
--                          full scan    with these indexes
--   bookings count            ~104 ms        ~6–10 ms
--   owners who book most      ~184 ms       ~37–39 ms
--   vets who earn most         ~90 ms        ~11 ms
--   Leash takings              ~79 ms         ~4 ms
--
-- Plain CREATE INDEX: it runs in this script's transaction and takes a
-- write lock on each table while it builds, which is a moment at today's
-- size. On a table with millions of rows, build each one by hand first with
-- CREATE INDEX CONCURRENTLY under the same name (outside a transaction),
-- then run this script, which skips an index that already exists.
-- ──────────────────────────────────────────────────────────────────────────
SET client_encoding = 'UTF8';

BEGIN;

DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM schema_version WHERE script = '007_created_at_indexes')
  THEN RAISE EXCEPTION 'Already applied on this database'; END IF;
END $$;

CREATE INDEX IF NOT EXISTS "bookings_createdAt_idx" ON public.bookings ("createdAt");
CREATE INDEX IF NOT EXISTS "vet_appointments_createdAt_idx" ON public.vet_appointments ("createdAt");
CREATE INDEX IF NOT EXISTS "payments_createdAt_idx" ON public.payments ("createdAt");

INSERT INTO schema_version (script) VALUES ('007_created_at_indexes');
COMMIT;
