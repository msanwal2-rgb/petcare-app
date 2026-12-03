-- ─────────────────────────────────────────────────────────────────────────
-- 009_own_images.sql — GDPR_PLAN.md Phase 1 (G5, G6). DATA ONLY: no schema
-- change, so petapp.sql changes only by its schema_version row.
--
-- Every avatar and pet photo becomes one of Leash's own photos, served from
-- the frontend's /photos/ folder (web/public/photos). Until now they were
-- Unsplash addresses, or any address a user typed, and every browser showing
-- one told that host the viewer's IP address. The API now accepts nothing
-- else (Leash.Core/Security/OwnImages.cs); this script brings existing rows
-- into line so nothing already stored keeps leaking.
--
--   1. An Unsplash address of a photo we hold  → our copy of it.
--   2. Any other address (Unsplash photos we do not hold, Google profile
--      pictures, anything typed):
--        avatars      → the default headshot, chosen exactly as
--                       Avatars.ForNewAccount does (first SHA-256 byte of the
--                       email, mod 15);
--        pet photos   → the species' stock photo (Avatars.StockPetPhoto);
--        application snapshots of a pet's photo → the pet's photo after
--                       steps 1–2, or empty if the pet is gone.
--   Empty values stay empty.
--
-- Safe to run on a database already in line: every UPDATE matches nothing.
-- ─────────────────────────────────────────────────────────────────────────
BEGIN;

DO $$ BEGIN
  IF EXISTS (SELECT 1 FROM schema_version WHERE script = '009_own_images')
  THEN RAISE EXCEPTION 'Already applied on this database'; END IF;
END $$;

-- The photos web/public/photos holds; the file name is the Unsplash id.
CREATE TEMP TABLE own_photo (id text PRIMARY KEY) ON COMMIT DROP;
INSERT INTO own_photo (id) VALUES
  ('photo-1425082661705-1834bfd09dca'),
  ('photo-1438761681033-6461ffad8d80'),
  ('photo-1444212477490-ca407925329e'),
  ('photo-1477884213360-7e9d7dcc1e48'),
  ('photo-1478098711619-5ab0b478d6e6'),
  ('photo-1487412720507-e7ab37603c6f'),
  ('photo-1494790108377-be9c29b29330'),
  ('photo-1495360010541-f48722b34f7d'),
  ('photo-1500648767791-00dcc994a43e'),
  ('photo-1506794778202-cad84cf45f1d'),
  ('photo-1507003211169-0a1dd7228f2d'),
  ('photo-1508214751196-bcfd4ca60f91'),
  ('photo-1514888286974-6c03e2ca1dba'),
  ('photo-1517423440428-a5a00ad493e8'),
  ('photo-1517849845537-4d257902454a'),
  ('photo-1518717758536-85ae29035b6d'),
  ('photo-1518791841217-8f162f1e1131'),
  ('photo-1519085360753-af0119f7cbe7'),
  ('photo-1531123897727-8f129e1688ce'),
  ('photo-1533738363-b7f9aef128ce'),
  ('photo-1534361960057-19889db9621e'),
  ('photo-1534528741775-53994a69daeb'),
  ('photo-1535930891776-0c2dfb7fda1a'),
  ('photo-1543466835-00a7907e9de1'),
  ('photo-1544005313-94ddf0286df2'),
  ('photo-1552053831-71594a27632d'),
  ('photo-1552058544-f2b08422138a'),
  ('photo-1561037404-61cd46aa615b'),
  ('photo-1568572933382-74d440642117'),
  ('photo-1573497019940-1c28c88b4f3e'),
  ('photo-1573865526739-10659fec78a5'),
  ('photo-1580489944761-15a19d654956'),
  ('photo-1583337130417-3346a1be7dee'),
  ('photo-1583512603805-3cc6b41f3edb'),
  ('photo-1583524505974-6facd53f4597'),
  ('photo-1583795128727-6ec3642408f8'),
  ('photo-1587300003388-59208cc962cb'),
  ('photo-1591871937573-74dbba515c4c'),
  ('photo-1592194996308-7b43878e84a6'),
  ('photo-1596492784531-6e6eb5ea9993'),
  ('photo-1596854407944-bf87f6fdd49e'),
  ('photo-1601758228041-f3b2795255f1'),
  ('photo-1607746882042-944635dfe10e');

-- 1. Unsplash addresses of photos we hold.
UPDATE public.users
SET "avatarUrl" = '/photos/' || substring("avatarUrl" FROM '^https://images\.unsplash\.com/(photo-[0-9a-f-]+)') || '.jpg'
WHERE substring("avatarUrl" FROM '^https://images\.unsplash\.com/(photo-[0-9a-f-]+)') IN (SELECT id FROM own_photo);

UPDATE public.pets
SET "photoUrl" = '/photos/' || substring("photoUrl" FROM '^https://images\.unsplash\.com/(photo-[0-9a-f-]+)') || '.jpg'
WHERE substring("photoUrl" FROM '^https://images\.unsplash\.com/(photo-[0-9a-f-]+)') IN (SELECT id FROM own_photo);

UPDATE public.adoption_applications
SET "petPhotoUrl" = '/photos/' || substring("petPhotoUrl" FROM '^https://images\.unsplash\.com/(photo-[0-9a-f-]+)') || '.jpg'
WHERE substring("petPhotoUrl" FROM '^https://images\.unsplash\.com/(photo-[0-9a-f-]+)') IN (SELECT id FROM own_photo);

-- 2. Everything else that is not one of ours. The pattern is OwnImages.cs's.
UPDATE public.users
SET "avatarUrl" = '/photos/'
  || (ARRAY['photo-1494790108377-be9c29b29330', 'photo-1500648767791-00dcc994a43e', 'photo-1438761681033-6461ffad8d80', 'photo-1507003211169-0a1dd7228f2d', 'photo-1544005313-94ddf0286df2', 'photo-1552058544-f2b08422138a', 'photo-1534528741775-53994a69daeb', 'photo-1506794778202-cad84cf45f1d', 'photo-1573497019940-1c28c88b4f3e', 'photo-1580489944761-15a19d654956', 'photo-1519085360753-af0119f7cbe7', 'photo-1607746882042-944635dfe10e', 'photo-1508214751196-bcfd4ca60f91', 'photo-1531123897727-8f129e1688ce', 'photo-1487412720507-e7ab37603c6f'])[get_byte(sha256(convert_to(email, 'UTF8')), 0) % 15 + 1]
  || '.jpg'
WHERE "avatarUrl" <> '' AND "avatarUrl" !~ '^/photos/[a-z0-9-]{1,100}\.jpg$';

UPDATE public.pets
SET "photoUrl" = CASE species
  WHEN 'cat'   THEN '/photos/photo-1514888286974-6c03e2ca1dba.jpg'
  WHEN 'other' THEN '/photos/photo-1425082661705-1834bfd09dca.jpg'
  ELSE              '/photos/photo-1517849845537-4d257902454a.jpg'
END
WHERE "photoUrl" <> '' AND "photoUrl" !~ '^/photos/[a-z0-9-]{1,100}\.jpg$';

UPDATE public.adoption_applications a
SET "petPhotoUrl" = coalesce((SELECT p."photoUrl" FROM public.pets p WHERE p.id = a."petId"), '')
WHERE "petPhotoUrl" <> '' AND "petPhotoUrl" !~ '^/photos/[a-z0-9-]{1,100}\.jpg$';

INSERT INTO schema_version (script) VALUES ('009_own_images');
COMMIT;
