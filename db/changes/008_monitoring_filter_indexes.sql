-- ──────────────────────────────────────────────────────────────────────────
-- 008 — indexes for the monitoring logs' filters (STATUS §3-MON, Phase 5).
--
-- Measured on the Phase 5 load database (10M api_requests over 30 days,
-- 2M activity_events over 12 months, rows in time order), through the API,
-- median of 5 warm runs. Before these, a filter no index served walked the
-- time index across every day in the window, and the capped count read the
-- whole window when fewer than 10,000 rows matched:
--
--                                            before      after
--   requests, a rare route, 31 days          771 ms       9 ms
--   requests, a route + 5xx, 31 days         771 ms      21 ms
--   requests, method DELETE, 31 days         553 ms      10 ms
--   requests, slower than 5 s, 31 days      4896 ms      13 ms
--   activity, acting as staff, 366 days      162 ms       7 ms
--   the charts, one source, 30 days          315 ms     121 ms   (api_stats_hourly)
--
-- The route index carries method and status (INCLUDE), so the route table's
-- link (route + method) narrowed to failures is counted from the index alone.
--
-- api_stats_hourly is a plain table (~24 MB for its index at 13 months).
-- api_requests and activity_events are partitioned: CREATE INDEX on the parent builds the index
-- on every partition, and every partition made later gets it too. It takes
-- a write lock on each partition while it builds — seconds at today's size.
-- On a server whose api_requests already holds millions of rows, build each
-- by hand first, without blocking writes (deploy/README.md, "Database"):
--   CREATE INDEX "<name>" ON ONLY public.<table> (...);              -- invalid until attached
--   CREATE INDEX CONCURRENTLY "<partition>_<suffix>" ON public.<partition> (...);   -- each partition
--   ALTER INDEX "<name>" ATTACH PARTITION "<partition>_<suffix>";     -- each partition
-- then run this script, which skips an index that already exists.
-- ──────────────────────────────────────────────────────────────────────────
SET client_encoding = 'UTF8';

BEGIN;

DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM schema_version WHERE script = '008_monitoring_filter_indexes')
  THEN RAISE EXCEPTION 'Already applied on this database'; END IF;
END $$;

CREATE INDEX IF NOT EXISTS "api_requests_routeTemplate_occurredAt_idx"
  ON public.api_requests ("routeTemplate", "occurredAt" DESC) INCLUDE (method, status);
CREATE INDEX IF NOT EXISTS "api_requests_method_occurredAt_idx"
  ON public.api_requests (method, "occurredAt" DESC);
CREATE INDEX IF NOT EXISTS "api_requests_durationMs_occurredAt_idx"
  ON public.api_requests ("durationMs", "occurredAt" DESC);
CREATE INDEX IF NOT EXISTS "activity_events_actorRole_occurredAt_idx"
  ON public.activity_events ("actorRole", "occurredAt" DESC);
CREATE INDEX IF NOT EXISTS "api_stats_hourly_source_hour_idx"
  ON public.api_stats_hourly (source, hour);

INSERT INTO schema_version (script) VALUES ('008_monitoring_filter_indexes');
COMMIT;
