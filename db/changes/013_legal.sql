-- ──────────────────────────────────────────────────────────────────────────
-- 013 — notices, acceptances and consents (GDPR_PLAN.md Phase 2; G7, G14,
-- D13, D16).
--
--   legal_documents          every version of the terms of service, the
--                            privacy notice and the cookie policy. A draft
--                            can be edited or deleted; once published a
--                            version is frozen (the trigger below refuses
--                            any change to it, or its deletion). "version"
--                            is given at publication, counting per kind and
--                            language. "legalReview" says whether a lawyer
--                            approved the text: 'pending' versions are shown
--                            with "DRAFT — PENDING LEGAL REVIEW"; 'approved'
--                            needs the approval's reference. "materialChange"
--                            false is a correction (a typo): people who
--                            accepted the version before it are not asked
--                            again.
--   terms_acceptances        who accepted which terms version, when, and
--                            where (signup, guest booking, Google sign-up,
--                            the update prompt), with the minimum age they
--                            confirmed. One row per person and version.
--   notice_acknowledgements  who was shown which privacy notice version and
--                            when they acknowledged it. Not consent: the
--                            notice is information, and acknowledging it
--                            agrees to nothing.
--   consents                 optional purposes only (P17 marketing email,
--                            P18 optional cookies — neither active, D13).
--                            Granting adds a row; withdrawing closes it, so
--                            the history stays. One open row per purpose.
--
-- No IP address, device or browser is stored with any of these: the record
-- needs who, what, which version, when and where — nothing else (GDPR_PLAN.md
-- Phase 2).
-- ──────────────────────────────────────────────────────────────────────────
SET client_encoding = 'UTF8';

BEGIN;

DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM schema_version WHERE script = '013_legal')
  THEN RAISE EXCEPTION 'Already applied on this database'; END IF;
END $$;

CREATE TABLE legal_documents (
  id text NOT NULL,
  kind text NOT NULL,
  language text DEFAULT 'en'::text NOT NULL,
  version integer,
  title text NOT NULL,
  body text NOT NULL,
  status text DEFAULT 'draft'::text NOT NULL,
  "legalReview" text DEFAULT 'pending'::text NOT NULL,
  "approvalReference" text DEFAULT ''::text NOT NULL,
  "materialChange" boolean DEFAULT true NOT NULL,
  "changeSummary" text DEFAULT ''::text NOT NULL,
  "effectiveAt" timestamp with time zone,
  "createdAt" timestamp with time zone NOT NULL,
  "createdBy" text,
  "updatedAt" timestamp with time zone NOT NULL,
  "publishedAt" timestamp with time zone,
  "publishedBy" text,
  CONSTRAINT legal_documents_kind_check CHECK (kind = ANY (ARRAY['terms'::text, 'privacy_notice'::text, 'cookie_policy'::text])),
  CONSTRAINT legal_documents_status_check CHECK (status = ANY (ARRAY['draft'::text, 'published'::text])),
  CONSTRAINT "legal_documents_legalReview_check" CHECK ("legalReview" = ANY (ARRAY['pending'::text, 'approved'::text])),
  CONSTRAINT legal_documents_published_check CHECK (status = 'draft'::text OR (version IS NOT NULL AND "publishedAt" IS NOT NULL AND "effectiveAt" IS NOT NULL)),
  CONSTRAINT legal_documents_approved_check CHECK ("legalReview" = 'pending'::text OR "approvalReference" <> ''::text)
);

ALTER TABLE ONLY legal_documents
  ADD CONSTRAINT legal_documents_pkey PRIMARY KEY (id);

ALTER TABLE ONLY legal_documents
  ADD CONSTRAINT legal_documents_kind_language_version_key UNIQUE (kind, language, version);

-- The current version of a kind: the newest published one already in effect.
CREATE INDEX legal_documents_published_idx ON legal_documents (kind, language, version DESC) WHERE status = 'published'::text;

-- A published version is the evidence every acceptance points at: frozen.
CREATE FUNCTION leash_legal_documents_frozen() RETURNS trigger
    LANGUAGE plpgsql
    AS $$
BEGIN
  IF OLD.status = 'published' THEN
    RAISE EXCEPTION 'legal document % is published and cannot be changed or deleted', OLD.id
      USING ERRCODE = 'restrict_violation';
  END IF;
  IF TG_OP = 'DELETE' THEN RETURN OLD; END IF;
  RETURN NEW;
END
$$;

CREATE TRIGGER legal_documents_frozen BEFORE DELETE OR UPDATE ON legal_documents
  FOR EACH ROW EXECUTE FUNCTION leash_legal_documents_frozen();

CREATE TABLE terms_acceptances (
  id text NOT NULL,
  "userId" text NOT NULL,
  "documentId" text NOT NULL,
  version integer NOT NULL,
  "acceptedAt" timestamp with time zone NOT NULL,
  source text NOT NULL,
  "confirmedMinimumAge" smallint
);

ALTER TABLE ONLY terms_acceptances
  ADD CONSTRAINT terms_acceptances_pkey PRIMARY KEY (id);

ALTER TABLE ONLY terms_acceptances
  ADD CONSTRAINT "terms_acceptances_userId_documentId_key" UNIQUE ("userId", "documentId");

ALTER TABLE ONLY terms_acceptances
  ADD CONSTRAINT "terms_acceptances_userId_fkey" FOREIGN KEY ("userId") REFERENCES users(id) ON UPDATE CASCADE ON DELETE CASCADE;

ALTER TABLE ONLY terms_acceptances
  ADD CONSTRAINT "terms_acceptances_documentId_fkey" FOREIGN KEY ("documentId") REFERENCES legal_documents(id) ON UPDATE CASCADE ON DELETE RESTRICT;

-- "Who has not accepted the current version": acceptances of one document.
CREATE INDEX "terms_acceptances_documentId_idx" ON terms_acceptances ("documentId");

CREATE TABLE notice_acknowledgements (
  id text NOT NULL,
  "userId" text NOT NULL,
  "documentId" text NOT NULL,
  version integer NOT NULL,
  "shownAt" timestamp with time zone NOT NULL,
  "acknowledgedAt" timestamp with time zone NOT NULL,
  source text NOT NULL
);

ALTER TABLE ONLY notice_acknowledgements
  ADD CONSTRAINT notice_acknowledgements_pkey PRIMARY KEY (id);

ALTER TABLE ONLY notice_acknowledgements
  ADD CONSTRAINT "notice_acknowledgements_userId_documentId_key" UNIQUE ("userId", "documentId");

ALTER TABLE ONLY notice_acknowledgements
  ADD CONSTRAINT "notice_acknowledgements_userId_fkey" FOREIGN KEY ("userId") REFERENCES users(id) ON UPDATE CASCADE ON DELETE CASCADE;

ALTER TABLE ONLY notice_acknowledgements
  ADD CONSTRAINT "notice_acknowledgements_documentId_fkey" FOREIGN KEY ("documentId") REFERENCES legal_documents(id) ON UPDATE CASCADE ON DELETE RESTRICT;

CREATE INDEX "notice_acknowledgements_documentId_idx" ON notice_acknowledgements ("documentId");

CREATE TABLE consents (
  id text NOT NULL,
  "userId" text NOT NULL,
  purpose text NOT NULL,
  "noticeDocumentId" text,
  "noticeVersion" integer,
  "grantedAt" timestamp with time zone NOT NULL,
  source text NOT NULL,
  "withdrawnAt" timestamp with time zone,
  "withdrawalSource" text
);

ALTER TABLE ONLY consents
  ADD CONSTRAINT consents_pkey PRIMARY KEY (id);

ALTER TABLE ONLY consents
  ADD CONSTRAINT "consents_userId_fkey" FOREIGN KEY ("userId") REFERENCES users(id) ON UPDATE CASCADE ON DELETE CASCADE;

-- At most one open consent per person and purpose; the closed ones are the history.
CREATE UNIQUE INDEX "consents_userId_purpose_open_key" ON consents ("userId", purpose) WHERE "withdrawnAt" IS NULL;

CREATE INDEX "consents_userId_idx" ON consents ("userId", "grantedAt" DESC);

INSERT INTO schema_version (script) VALUES ('013_legal');
COMMIT;
