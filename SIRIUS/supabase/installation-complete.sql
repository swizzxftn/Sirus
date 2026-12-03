-- =====================================================================
--  SIRIUS — installation COMPLÈTE (catalogue + stockage + comptes +
--  abonnements + liens de paiement).
--
--  Où : Supabase → SQL Editor → New query → coller tout → Run.
--  Le script est idempotent : relancez-le autant de fois que nécessaire,
--  il ne détruit aucune donnée existante.
--
--  Les comptes ne sont PAS créés ici : ils vivent dans auth.users et sont
--  gérés par Supabase Auth (page « Créer un compte » de l'application).
--  Ce script ajoute ce que l'application lit ensuite.
-- =====================================================================

-- ---------------------------------------------------------------------
-- 1. CATALOGUE — une ligne par jeu
-- ---------------------------------------------------------------------
create table if not exists public.catalogue (
  id              text primary key,
  title           text not null,
  category        text,
  description     text,
  cover_url       text,          -- visuel public (bucket « sirius »)
  torrent_url     text,          -- fichier .torrent public
  file_url        text,          -- ou téléchargement direct HTTPS
  size_bytes      bigint,
  file_size_bytes bigint,
  featured        boolean default false,
  niveau          int default 1, -- 1 petits, 2 + moyens, 3 tous
  position        int default 0,
  created_at      timestamptz default now()
);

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

-- Lecture publique : l'application lit le catalogue avant comme après
-- connexion (les deux rôles doivent donc être autorisés).
alter table public.catalogue enable row level security;

drop policy if exists "catalogue lecture publique" on public.catalogue;
create policy "catalogue lecture publique"
  on public.catalogue for select
  to anon, authenticated
  using (true);

grant select on public.catalogue to anon, authenticated;

-- ---------------------------------------------------------------------
-- 2. STOCKAGE — visuels, .torrent et fichiers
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
-- 3. ABONNEMENTS — une ligne par compte
-- ---------------------------------------------------------------------
create table if not exists public.abonnements (
  user_id uuid primary key references auth.users (id) on delete cascade,
  email   text,
  statut  text not null default 'inactif',  -- 'actif' ou 'inactif'
  niveau  int  not null default 1,          -- 1 petits, 2 + moyens, 3 tous
  fin     timestamptz,                      -- date de fin
  maj     timestamptz not null default now()
);

alter table public.abonnements add column if not exists email  text;
alter table public.abonnements add column if not exists statut text not null default 'inactif';
alter table public.abonnements add column if not exists niveau int  not null default 1;
alter table public.abonnements add column if not exists fin    timestamptz;
alter table public.abonnements add column if not exists maj    timestamptz not null default now();

create index if not exists abonnements_email_idx on public.abonnements (lower(email));

alter table public.abonnements enable row level security;

-- Chaque compte ne lit que sa ligne. Aucune écriture côté client :
-- seul le SQL Editor (ou le service_role) active un abonnement.
drop policy if exists "abonnement lecture proprietaire" on public.abonnements;
create policy "abonnement lecture proprietaire"
  on public.abonnements for select
  to authenticated
  using (auth.uid() = user_id);

grant select on public.abonnements to authenticated;

-- Ligne créée automatiquement à chaque inscription.
create or replace function public.sirius_nouvel_abonne()
returns trigger
language plpgsql
security definer
as $$
begin
  insert into public.abonnements (user_id, email, statut, niveau)
  values (new.id, new.email, 'inactif', 1)
  on conflict (user_id) do nothing;
  return new;
end;
$$;

drop trigger if exists sirius_abonnement_creation on auth.users;
create trigger sirius_abonnement_creation
  after insert on auth.users
  for each row execute function public.sirius_nouvel_abonne();

-- Rattrapage : crée la ligne des comptes déjà inscrits avant ce script.
insert into public.abonnements (user_id, email, statut, niveau)
select u.id, u.email, 'inactif', 1
  from auth.users u
on conflict (user_id) do nothing;

-- ---------------------------------------------------------------------
-- 4. LIENS DE PAIEMENT SumUp — un lien par niveau
-- ---------------------------------------------------------------------
create table if not exists public.liens_paiement (
  niveau  int primary key check (niveau between 1 and 3),
  url     text not null,
  libelle text
);

alter table public.liens_paiement enable row level security;

drop policy if exists "liens paiement lecture publique" on public.liens_paiement;
create policy "liens paiement lecture publique"
  on public.liens_paiement for select
  to anon, authenticated
  using (true);

grant select on public.liens_paiement to anon, authenticated;

-- ---------------------------------------------------------------------
-- 5. RECHARGE DU CACHE DE L'API
-- ---------------------------------------------------------------------
notify pgrst, 'reload schema';

-- =====================================================================
--  APRÈS L'EXÉCUTION — à faire dans le tableau de bord Supabase
--  Authentication → Providers → Email : activé
--  Authentication → Providers → Email → « Confirm email » : désactivé
--  pour tester sans attendre un e-mail (Supabase limite l'envoi direct).
--
--  RÉGLAGES UTILES (décommentez ce dont vous avez besoin)
-- =====================================================================
--
-- a) Vos trois liens de paiement :
-- insert into public.liens_paiement (niveau, url, libelle) values
--   (1, 'https://pay.sumup.com/b2c/XXXXXXXX', 'Niveau 1 — petits jeux'),
--   (2, 'https://pay.sumup.com/b2c/YYYYYYYY', 'Niveau 2 — petits et moyens jeux'),
--   (3, 'https://pay.sumup.com/b2c/ZZZZZZZZ', 'Niveau 3 — tous les jeux')
-- on conflict (niveau) do update set url = excluded.url, libelle = excluded.libelle;
--
-- b) Activer (ou prolonger) un abonnement après paiement :
-- update public.abonnements
--    set statut = 'actif', niveau = 3, fin = now() + interval '30 days',
--        maj = now()
--  where lower(email) = lower('client@exemple.fr');
--
-- c) Créer un compte de test directement en SQL (si vous ne voulez pas
--    passer par l'application). Le mot de passe est haché par Supabase :
-- select auth.uid(); -- ne rien faire ici : utilisez plutôt l'application,
--                    -- ou le tableau de bord Authentication → Add user.
--
-- d) Vérifier l'état général :
-- select a.email, a.statut, a.niveau, a.fin
--   from public.abonnements a
--   order by a.maj desc;
--
-- e) Vérifier que la sécurité est bien en place (doit renvoyer 1 ligne) :
-- select tablename, rowsecurity
--   from pg_tables
--  where schemaname = 'public'
--    and tablename in ('catalogue', 'abonnements', 'liens_paiement');
--
-- f) Écriture du catalogue avec la clé publique « anon » : à n'activer que
--    si vous acceptez que n'importe qui puisse modifier le catalogue.
--    Préférez SIRIUS Admin, qui utilise la clé service_role.
--
-- drop policy if exists "catalogue ecriture anon" on public.catalogue;
-- create policy "catalogue ecriture anon"
--   on public.catalogue for all
--   to anon
--   using (true) with check (true);
--
-- drop policy if exists "sirius ecriture anon" on storage.objects;
-- create policy "sirius ecriture anon"
--   on storage.objects for all
--   to anon
--   using (bucket_id = 'sirius')
--   with check (bucket_id = 'sirius');
