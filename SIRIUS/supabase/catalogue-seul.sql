-- =====================================================================
--  SIRIUS — catalogue uniquement (ajout / suppression de jeux)
--
--  OÙ    : Supabase → SQL Editor → New query → coller tout → Run.
--  QUAND : si vous voulez seulement que SIRIUSAdmin puisse publier et
--          supprimer des jeux, sans abonnements ni liens de paiement.
--          Pour tout installer d'un coup, utilisez installation.sql.
--  SÛRETÉ: idempotent — relancer le script ne détruit aucune donnée.
-- =====================================================================


-- ---------------------------------------------------------------------
--  1. La table qui EST le catalogue : une ligne = un jeu affiché
-- ---------------------------------------------------------------------
create table if not exists public.catalogue (
  id              text primary key,   -- identifiant/slug, ex. « hollow-knight-3 »
  title           text not null,
  category        text,
  description     text,
  cover_url       text,               -- visuel public (bucket « sirius »)
  torrent_url     text,               -- fichier .torrent public
  file_url        text,               -- ou téléchargement direct HTTPS
  size_bytes      bigint,
  file_size_bytes bigint,
  featured        boolean default false,  -- bannière « À la une »
  niveau          int default 1,          -- 1 petits jeux, 2 moyens, 3 tous
  position        int default 0,          -- ordre d'affichage
  created_at      timestamptz default now()
);

-- Colonnes ajoutées si la table existait déjà (anciennes versions).
alter table public.catalogue add column if not exists category        text;
alter table public.catalogue add column if not exists description     text;
alter table public.catalogue add column if not exists cover_url       text;
alter table public.catalogue add column if not exists torrent_url     text;
alter table public.catalogue add column if not exists file_url        text;
alter table public.catalogue add column if not exists size_bytes      bigint;
alter table public.catalogue add column if not exists file_size_bytes bigint;
alter table public.catalogue add column if not exists featured        boolean default false;
alter table public.catalogue add column if not exists niveau          int default 1;
alter table public.catalogue add column if not exists position        int default 0;
alter table public.catalogue add column if not exists created_at      timestamptz default now();

create index if not exists catalogue_position_idx on public.catalogue (position, created_at desc);
create index if not exists catalogue_niveau_idx   on public.catalogue (niveau);

-- Lecture publique : le client lit le catalogue avant connexion (anon)
-- comme après connexion (authenticated).
alter table public.catalogue enable row level security;

drop policy if exists "catalogue lecture publique" on public.catalogue;
create policy "catalogue lecture publique"
  on public.catalogue for select
  to anon, authenticated
  using (true);

grant usage on schema public to anon, authenticated;
grant select on public.catalogue to anon, authenticated;

-- Aucune politique d'écriture : l'atelier écrit avec la clé service_role,
-- qui ignore le RLS. Un client ne peut donc jamais modifier le catalogue.


-- ---------------------------------------------------------------------
--  2. Le stockage des visuels, .torrent et fichiers
-- ---------------------------------------------------------------------
insert into storage.buckets (id, name, public)
values ('sirius', 'sirius', true)
on conflict (id) do update set public = true;

drop policy if exists "sirius lecture publique" on storage.objects;
create policy "sirius lecture publique"
  on storage.objects for select
  to anon, authenticated
  using (bucket_id = 'sirius');


-- ---------------------------------------------------------------------
--  3. Vérification (facultatif) : doit renvoyer une ligne « catalogue »
--     avec public = true, puis 0 (table vide au départ, c'est normal).
-- ---------------------------------------------------------------------
select id, public from storage.buckets where id = 'sirius';
select count(*) as fiches from public.catalogue;
