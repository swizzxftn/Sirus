-- =====================================================================
--  SIRIUS — installation complète du catalogue sur Supabase
--  Supabase → SQL Editor → New query → coller → Run.
--  Le script est idempotent : il peut être relancé sans risque.
-- =====================================================================

-- 1. Table des fiches ------------------------------------------------
create table if not exists public.catalogue (
  id              text primary key,
  title           text not null,
  category        text,
  description     text,
  cover_url       text,          -- URL publique du visuel
  torrent_url     text,          -- URL publique du fichier .torrent
  file_url        text,          -- URL publique du fichier en téléchargement direct
  file_size_bytes bigint,
  size_bytes      bigint,
  featured        boolean default false,
  position        int default 0,
  created_at      timestamptz default now()
);

-- Colonnes ajoutées par les versions suivantes (table déjà existante) --
alter table public.catalogue add column if not exists cover_url       text;
alter table public.catalogue add column if not exists torrent_url     text;
alter table public.catalogue add column if not exists file_url        text;
alter table public.catalogue add column if not exists file_size_bytes bigint;
alter table public.catalogue add column if not exists size_bytes      bigint;
alter table public.catalogue add column if not exists featured        boolean default false;
alter table public.catalogue add column if not exists position        int default 0;
alter table public.catalogue add column if not exists created_at      timestamptz default now();

-- 2. Sécurité de la table : lecture publique -------------------------
alter table public.catalogue enable row level security;

drop policy if exists "catalogue lecture publique" on public.catalogue;
create policy "catalogue lecture publique"
  on public.catalogue for select
  to anon
  using (true);

-- 3. Bucket de stockage public (visuels, .torrent, fichiers) ---------
insert into storage.buckets (id, name, public)
values ('sirius', 'sirius', true)
on conflict (id) do update set public = true;

drop policy if exists "sirius lecture publique" on storage.objects;
create policy "sirius lecture publique"
  on storage.objects for select
  to anon
  using (bucket_id = 'sirius');

-- 4. Écriture --------------------------------------------------------
-- A) Si vous publiez depuis SIRIUS Admin avec la clé « service_role »,
--    rien d'autre n'est nécessaire : cette clé contourne les RLS.
-- B) Pour publier avec la clé publique « anon », décommentez le bloc
--    ci-dessous. ⚠ La clé anon est publique et embarquée dans
--    l'exécutable : n'importe qui pourrait alors modifier le catalogue.
--
-- drop policy if exists "catalogue ecriture anon" on public.catalogue;
-- create policy "catalogue ecriture anon"
--   on public.catalogue for all
--   to anon
--   using (true)
--   with check (true);
--
-- drop policy if exists "sirius ecriture anon" on storage.objects;
-- create policy "sirius ecriture anon"
--   on storage.objects for all
--   to anon
--   using (bucket_id = 'sirius')
--   with check (bucket_id = 'sirius');

-- 5. Recharge le cache de schéma de l'API ----------------------------
-- Sans cette ligne, PostgREST peut répondre « PGRST204 : column not found »
-- alors que la colonne existe.
notify pgrst, 'reload schema';

-- =====================================================================
--  Exemple de fiche (optionnel : l'atelier le fait pour vous)
-- =====================================================================
-- insert into public.catalogue (id, title, category, description, cover_url, torrent_url, featured, position)
-- values (
--   'exemple-1',
--   'Titre de la fiche',
--   'Jeu vidéo',
--   'Description affichée dans la fiche.',
--   'https://bihdcohcjnzdtfeisfwj.supabase.co/storage/v1/object/public/sirius/visuel.jpg',
--   'https://bihdcohcjnzdtfeisfwj.supabase.co/storage/v1/object/public/sirius/fichier.torrent',
--   true,
--   0
-- );
