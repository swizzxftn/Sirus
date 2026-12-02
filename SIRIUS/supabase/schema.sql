-- =====================================================================
--  SIRIUS — catalogue hébergé sur Supabase
--  À exécuter dans Supabase : Dashboard → SQL Editor → New query.
-- =====================================================================

-- 1. Table des fiches -------------------------------------------------
create table if not exists public.catalogue (
  id          text primary key,
  title       text not null,
  category    text,
  description text,
  cover_url   text,          -- URL publique du visuel
  torrent_url text,          -- URL publique du fichier .torrent
  file_url    text,          -- URL publique du fichier en téléchargement direct
  file_size_bytes bigint,
  size_bytes  bigint,
  featured    boolean default false,
  position    int default 0,
  created_at  timestamptz default now()
);

-- Colonnes ajoutées après coup (table déjà existante) -----------------
alter table public.catalogue add column if not exists file_url text;
alter table public.catalogue add column if not exists file_size_bytes bigint;

-- Recharge le cache de schéma de l'API (sinon PostgREST répond PGRST204).
notify pgrst, 'reload schema';

-- 2. Lecture publique (clé anon), écriture réservée --------------------
alter table public.catalogue enable row level security;

drop policy if exists "catalogue lecture publique" on public.catalogue;
create policy "catalogue lecture publique"
  on public.catalogue for select
  to anon
  using (true);

-- 3. Bucket de stockage public pour les visuels et les .torrent -------
insert into storage.buckets (id, name, public)
values ('sirius', 'sirius', true)
on conflict (id) do update set public = true;

drop policy if exists "sirius lecture publique" on storage.objects;
create policy "sirius lecture publique"
  on storage.objects for select
  to anon
  using (bucket_id = 'sirius');

-- 4. Exemple de fiche ------------------------------------------------
-- Remplacez l'identifiant du projet. Les URL suivent le modèle
-- https://<projet>.supabase.co/storage/v1/object/public/sirius/<fichier>
--
-- insert into public.catalogue (id, title, category, description, cover_url, torrent_url, featured, position)
-- values (
--   'exemple-1',
--   'Titre de la fiche',
--   'Jeu vidéo',
--   'Description affichée dans la fiche.',
--   'https://VOTRE-PROJET.supabase.co/storage/v1/object/public/sirius/visuel.jpg',
--   'https://VOTRE-PROJET.supabase.co/storage/v1/object/public/sirius/fichier.torrent',
--   true,
--   0
-- );
