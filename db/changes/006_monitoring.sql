-- ──────────────────────────────────────────────────────────────────────────
-- 006 — monitoring: where the admin console's logs live (STATUS §3-MON).
--
-- Three kinds of record, stored the way each one needs:
--
--   activity_events   business actions (a booking requested, a vet declining,
--                     days published). Written in the SAME transaction as the
--                     action, so it can never be lost or invented. Kept
--                     indefinitely. Partitioned by month.
--   error_groups +    things that broke, grouped by fingerprint, with every
--   error_events      occurrence. Low volume. Kept 90 days.
--   api_requests      every API call. The high-volume one: written in batches
--                     off the request path, partitioned by DAY so 30-day
--                     retention is a DROP of whole days, not a DELETE.
--   api_stats_hourly  per-hour counts the charts read, so a chart never scans
--                     raw requests. Kept 13 months.
--
-- Partitions are created at run time by the telemetry maintenance job
-- (Leash.Api/Jobs/TelemetryMaintenanceWorker), never by this script: a script
-- that created "this month's" partition would build a different schema
-- depending on the day it ran, and verify.sh would drift. Each partitioned
-- table has a DEFAULT partition instead, so a row whose partition does not
-- exist yet still lands; leash_ensure_partition() moves such rows into the
-- partition when it is created.
--
-- Ids are bigint identities, not the app's text ids: these tables are the
-- largest in the database, nothing references them by foreign key, and the
-- ids never leave the admin console.
--
-- No foreign keys onto users: a log must not block deleting (or scrubbing) an
-- account, and a log row must outlive the thing it describes.
-- ──────────────────────────────────────────────────────────────────────────
SET client_encoding = 'UTF8';

BEGIN;

DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM schema_version WHERE script = '006_monitoring')
  THEN RAISE EXCEPTION 'Already applied on this database'; END IF;
END $$;

-- ── Helpers ──────────────────────────────────────────────────────────────

-- Create one range partition of a table partitioned on "occurredAt". Returns
-- false when it already exists. Rows already sitting in the table's DEFAULT
-- partition for that range (the job was down, or a clock ran ahead) are moved
-- into it, so creating a partition never fails on, or loses, a stray row.
CREATE FUNCTION public.leash_ensure_partition(parent text, part text, lo timestamp with time zone, hi timestamp with time zone) RETURNS boolean
    LANGUAGE plpgsql
    AS $$
DECLARE
  def text := parent || '_default';
  stray bigint;
BEGIN
  IF to_regclass(format('public.%I', part)) IS NOT NULL THEN
    RETURN false;
  END IF;

  EXECUTE format('SELECT count(*) FROM public.%I WHERE "occurredAt" >= $1 AND "occurredAt" < $2', def)
    INTO stray USING lo, hi;

  IF stray = 0 THEN
    EXECUTE format('CREATE TABLE public.%I PARTITION OF public.%I FOR VALUES FROM (%L) TO (%L)',
                   part, parent, lo, hi);
  ELSE
    EXECUTE format('CREATE TABLE public.%I (LIKE public.%I INCLUDING DEFAULTS INCLUDING CONSTRAINTS)',
                   part, parent);
    EXECUTE format('WITH moved AS (DELETE FROM public.%I WHERE "occurredAt" >= $1 AND "occurredAt" < $2 RETURNING *) '
                   'INSERT INTO public.%I SELECT * FROM moved', def, part)
      USING lo, hi;
    EXECUTE format('ALTER TABLE public.%I ATTACH PARTITION public.%I FOR VALUES FROM (%L) TO (%L)',
                   parent, part, lo, hi);
  END IF;

  RETURN true;
END
$$;

-- Element-wise sum of two count arrays, padding the shorter with zeros. The
-- hourly stats upsert adds a batch's duration histogram to the stored one.
CREATE FUNCTION public.leash_add_counts(a bigint[], b bigint[]) RETURNS bigint[]
    LANGUAGE sql IMMUTABLE PARALLEL SAFE
    AS $$
  SELECT coalesce(array_agg(coalesce(x, 0) + coalesce(y, 0) ORDER BY i), '{}'::bigint[])
  FROM unnest(a, b) WITH ORDINALITY AS t(x, y, i)
$$;

-- ── Activity: business actions ───────────────────────────────────────────

CREATE TABLE public.activity_events (
    id bigint GENERATED ALWAYS AS IDENTITY,
    "occurredAt" timestamp with time zone NOT NULL,
    "actorUserId" text,
    "actorRole" text NOT NULL,
    action text NOT NULL,
    category text NOT NULL,
    "targetType" text DEFAULT ''::text NOT NULL,
    "targetId" text DEFAULT ''::text NOT NULL,
    "subjectUserId" text,
    summary text NOT NULL,
    metadata jsonb,
    ip inet,
    source text DEFAULT 'unknown'::text NOT NULL,
    "requestId" text DEFAULT ''::text NOT NULL,
    CONSTRAINT activity_events_pkey PRIMARY KEY (id, "occurredAt")
) PARTITION BY RANGE ("occurredAt");

COMMENT ON COLUMN public.activity_events."actorRole" IS 'owner | caretaker | vet | shelter | staff | guest | system';
COMMENT ON COLUMN public.activity_events."subjectUserId" IS 'The other party (the owner a vet declined), so filtering by a user finds actions done TO them as well as BY them';

CREATE TABLE public.activity_events_default PARTITION OF public.activity_events DEFAULT;

CREATE INDEX "activity_events_occurredAt_id_idx" ON public.activity_events ("occurredAt" DESC, id DESC);
CREATE INDEX "activity_events_actorUserId_occurredAt_idx" ON public.activity_events ("actorUserId", "occurredAt" DESC) WHERE ("actorUserId" IS NOT NULL);
CREATE INDEX "activity_events_subjectUserId_occurredAt_idx" ON public.activity_events ("subjectUserId", "occurredAt" DESC) WHERE ("subjectUserId" IS NOT NULL);
CREATE INDEX "activity_events_action_occurredAt_idx" ON public.activity_events (action, "occurredAt" DESC);
CREATE INDEX "activity_events_category_occurredAt_idx" ON public.activity_events (category, "occurredAt" DESC);
CREATE INDEX "activity_events_target_occurredAt_idx" ON public.activity_events ("targetType", "targetId", "occurredAt" DESC);

-- ── Errors ───────────────────────────────────────────────────────────────

CREATE TABLE public.error_groups (
    fingerprint text NOT NULL,
    origin text NOT NULL,
    title text NOT NULL,
    "exceptionType" text DEFAULT ''::text NOT NULL,
    "routeTemplate" text DEFAULT ''::text NOT NULL,
    status text DEFAULT 'open'::text NOT NULL,
    "eventCount" bigint DEFAULT 0 NOT NULL,
    "firstSeenAt" timestamp with time zone NOT NULL,
    "lastSeenAt" timestamp with time zone NOT NULL,
    "resolvedAt" timestamp with time zone,
    "resolvedBy" text,
    CONSTRAINT error_groups_pkey PRIMARY KEY (fingerprint)
);

COMMENT ON COLUMN public.error_groups.origin IS 'server | job | browser';
COMMENT ON COLUMN public.error_groups.status IS 'open | resolved | ignored';

CREATE INDEX "error_groups_status_lastSeenAt_idx" ON public.error_groups (status, "lastSeenAt" DESC, fingerprint);
CREATE INDEX "error_groups_lastSeenAt_idx" ON public.error_groups ("lastSeenAt" DESC, fingerprint);

CREATE TABLE public.error_events (
    id bigint GENERATED ALWAYS AS IDENTITY,
    fingerprint text NOT NULL,
    "occurredAt" timestamp with time zone NOT NULL,
    origin text NOT NULL,
    level text DEFAULT 'error'::text NOT NULL,
    "exceptionType" text DEFAULT ''::text NOT NULL,
    message text DEFAULT ''::text NOT NULL,
    "stackTrace" text DEFAULT ''::text NOT NULL,
    method text DEFAULT ''::text NOT NULL,
    "routeTemplate" text DEFAULT ''::text NOT NULL,
    path text DEFAULT ''::text NOT NULL,
    status smallint,
    "userId" text,
    ip inet,
    "userAgent" text DEFAULT ''::text NOT NULL,
    source text DEFAULT 'unknown'::text NOT NULL,
    "appVersion" text DEFAULT ''::text NOT NULL,
    "requestId" text DEFAULT ''::text NOT NULL,
    metadata jsonb,
    CONSTRAINT error_events_pkey PRIMARY KEY (id)
);

CREATE INDEX "error_events_fingerprint_occurredAt_idx" ON public.error_events (fingerprint, "occurredAt" DESC, id DESC);
CREATE INDEX "error_events_occurredAt_id_idx" ON public.error_events ("occurredAt" DESC, id DESC);
CREATE INDEX "error_events_userId_occurredAt_idx" ON public.error_events ("userId", "occurredAt" DESC) WHERE ("userId" IS NOT NULL);

-- ── API requests ─────────────────────────────────────────────────────────

-- Never a body, a cookie or an Authorization header; the query string is
-- stored with secret-looking parameters redacted (Phase 1's writer).
CREATE TABLE public.api_requests (
    id bigint GENERATED ALWAYS AS IDENTITY,
    "occurredAt" timestamp with time zone NOT NULL,
    method text NOT NULL,
    "routeTemplate" text DEFAULT ''::text NOT NULL,
    path text NOT NULL,
    query text DEFAULT ''::text NOT NULL,
    status smallint NOT NULL,
    "durationMs" integer NOT NULL,
    "requestBytes" integer,
    "responseBytes" integer,
    "userId" text,
    ip inet,
    "userAgent" text DEFAULT ''::text NOT NULL,
    source text DEFAULT 'unknown'::text NOT NULL,
    "appVersion" text DEFAULT ''::text NOT NULL,
    "requestId" text DEFAULT ''::text NOT NULL,
    "errorEventId" bigint,
    CONSTRAINT api_requests_pkey PRIMARY KEY (id, "occurredAt")
) PARTITION BY RANGE ("occurredAt");

COMMENT ON COLUMN public.api_requests.source IS 'Reported by the client (X-Leash-Platform) or inferred: web | ios | android | mobile | unknown. Never used to grant anything';

CREATE TABLE public.api_requests_default PARTITION OF public.api_requests DEFAULT;

CREATE INDEX "api_requests_occurredAt_id_idx" ON public.api_requests ("occurredAt" DESC, id DESC);
CREATE INDEX "api_requests_userId_occurredAt_idx" ON public.api_requests ("userId", "occurredAt" DESC) WHERE ("userId" IS NOT NULL);
CREATE INDEX "api_requests_status_occurredAt_idx" ON public.api_requests (status, "occurredAt" DESC);
CREATE INDEX "api_requests_ip_occurredAt_idx" ON public.api_requests (ip, "occurredAt" DESC) WHERE (ip IS NOT NULL);

CREATE TABLE public.api_stats_hourly (
    hour timestamp with time zone NOT NULL,
    "routeTemplate" text NOT NULL,
    method text NOT NULL,
    "statusClass" smallint NOT NULL,
    source text NOT NULL,
    count bigint DEFAULT 0 NOT NULL,
    "durationMsSum" bigint DEFAULT 0 NOT NULL,
    "durationMsMax" integer DEFAULT 0 NOT NULL,
    "durationBuckets" bigint[] DEFAULT '{0,0,0,0,0,0,0,0,0,0}'::bigint[] NOT NULL,
    CONSTRAINT api_stats_hourly_pkey PRIMARY KEY (hour, "routeTemplate", method, "statusClass", source)
);

COMMENT ON COLUMN public.api_stats_hourly."statusClass" IS '2, 3, 4 or 5: the hundreds digit of the status';
COMMENT ON COLUMN public.api_stats_hourly."durationBuckets" IS 'Request counts by duration, upper bounds in ms: 10, 25, 50, 100, 250, 500, 1000, 2500, 5000, then everything slower';

INSERT INTO schema_version (script) VALUES ('006_monitoring');
COMMIT;
