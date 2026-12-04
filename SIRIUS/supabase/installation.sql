-- =====================================================================
--  SIRIUS — installation complète de la base
--  LE SEUL script à exécuter. Idempotent : le relancer ne détruit rien.
--
--  OÙ    : Supabase → SQL Editor → New query → coller tout → Run.
--  QUOI  : 1 catalogue · 2 stockage · 3 abonnements · 4 liens de paiement
--          5 réglages · 6 rechargement de l'API · 7 fonctions d'admin
--          8 vérifications
--  APRÈS : coller la clé service_role dans SIRIUSAdmin.exe (Project
--          Settings → API), puis « Tester la connexion ».
-- =====================================================================


-- =====================================================================
--  1. CATALOGUE — une ligne par jeu ; c'est la seule source du client
-- =====================================================================
create table if not exists public.catalogue (
  id              text primary key,
  title           text not null,
  category        text,
  description     text,
  cover_url       text,                  -- visuel public (bucket « sirius »)
  torrent_url     text,                  -- fichier .torrent public
  file_url        text,                  -- ou téléchargement direct HTTPS
  size_bytes      bigint,
  file_size_bytes bigint,
  featured        boolean default false, -- bannière « À la une »
  niveau          int default 1,         -- 1 Basic, 2 Plus, 3 Max
  position        int default 0,         -- ordre d'affichage
  created_at      timestamptz default now()
);

-- Colonnes manquantes sur une table créée par une version antérieure.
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


-- =====================================================================
--  2. STOCKAGE — visuels, .torrent et fichiers servis par URL publique
-- =====================================================================
insert into storage.buckets (id, name, public)
values ('sirius', 'sirius', true)
on conflict (id) do update set public = true;

drop policy if exists "sirius lecture publique" on storage.objects;
create policy "sirius lecture publique"
  on storage.objects for select
  to anon, authenticated
  using (bucket_id = 'sirius');


-- =====================================================================
--  3. ABONNEMENTS — un compte = une ligne
-- =====================================================================
create table if not exists public.abonnements (
  user_id uuid primary key references auth.users (id) on delete cascade,
  email   text,
  statut  text not null default 'inactif',  -- 'actif' ou 'inactif'
  niveau  int  not null default 1,          -- 1 Basic, 2 Plus, 3 Max
  fin     timestamptz,                      -- date de fin d'accès
  maj     timestamptz not null default now()
);

alter table public.abonnements add column if not exists email  text;
alter table public.abonnements add column if not exists statut text not null default 'inactif';
alter table public.abonnements add column if not exists niveau int  not null default 1;
alter table public.abonnements add column if not exists fin    timestamptz;
alter table public.abonnements add column if not exists maj    timestamptz not null default now();

create index if not exists abonnements_email_idx on public.abonnements (lower(email));

alter table public.abonnements enable row level security;

-- Chaque compte ne lit que sa propre ligne. Aucune politique d'écriture :
-- seul le propriétaire du projet (SQL Editor ou clé service_role) peut
-- activer, prolonger ou couper un accès.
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
set search_path = public
as $fonction$
begin
  insert into public.abonnements (user_id, email, statut, niveau)
  values (new.id, new.email, 'inactif', 1)
  on conflict (user_id) do nothing;

  return new;
end;
$fonction$;

-- Le déclencheur, lui, vit dans le schéma auth : si le rôle courant n'y a
-- pas accès, on le signale sans interrompre le reste du script.
do $bloc$
begin
  drop trigger if exists sirius_abonnement_creation on auth.users;
  create trigger sirius_abonnement_creation
    after insert on auth.users
    for each row execute function public.sirius_nouvel_abonne();
exception
  when insufficient_privilege then
    raise notice 'Déclencheur auth.users non créé (droits insuffisants) : les comptes existants restent rattrapés par le script.';
end;
$bloc$;

-- Date de modification tenue à jour automatiquement.
create or replace function public.sirius_abonnement_maj()
returns trigger
language plpgsql
as $fonction$
begin
  new.maj := now();
  return new;
end;
$fonction$;

drop trigger if exists sirius_abonnement_maj on public.abonnements;
create trigger sirius_abonnement_maj
  before update on public.abonnements
  for each row execute function public.sirius_abonnement_maj();

-- Rattrapage : les comptes créés avant ce script reçoivent leur ligne.
insert into public.abonnements (user_id, email, statut, niveau)
select u.id, u.email, 'inactif', 1
  from auth.users u
on conflict (user_id) do nothing;

-- Remise à niveau des valeurs aberrantes.
update public.abonnements
   set niveau = 1
 where niveau is null or niveau < 1 or niveau > 3;

update public.abonnements
   set statut = 'inactif'
 where statut is null or btrim(statut) = '';

-- Les e-mails peuvent manquer sur d'anciennes lignes : on les recomplète.
update public.abonnements a
   set email = u.email
  from auth.users u
 where u.id = a.user_id
   and (a.email is null or a.email <> u.email);


-- =====================================================================
--  4. LIENS DE PAIEMENT SumUp — un lien par niveau
-- =====================================================================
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


-- =====================================================================
--  5. RÉGLAGES — l'URL publique du projet, utilisée par les fonctions
--     du point 7 pour construire les liens des visuels et des .torrent.
--     Si votre référence de projet est différente, corrigez la ligne
--     « update » ci-dessous (une seule fois).
-- =====================================================================
create table if not exists public.sirius_reglages (
  id       int primary key default 1 check (id = 1),
  base_url text not null default 'https://bihdcohcjnzdtfeisfwj.supabase.co'
);

insert into public.sirius_reglages (id) values (1) on conflict (id) do nothing;

alter table public.sirius_reglages enable row level security;

-- Exemple : update public.sirius_reglages set base_url = 'https://<votre-ref>.supabase.co' where id = 1;


-- =====================================================================
--  6. RECHARGE DU CACHE DE L'API
--     Sans cela, PostgREST peut répondre « PGRST204 : column not found »
--     alors que la colonne existe.
-- =====================================================================
notify pgrst, 'reload schema';


-- =====================================================================
--  7. ADMINISTRATION DEPUIS LE SERVEUR (voie de secours)
--
--  Utile sans poste Windows : ces deux fonctions publient et suppriment
--  une fiche depuis l'éditeur SQL, exactement comme SIRIUSAdmin.exe.
--  Elles sont « security definer » et retirées des rôles anon /
--  authenticated : seul le propriétaire du projet peut les appeler.
-- =====================================================================

-- a) Publier ou mettre à jour une fiche.
--    p_dossier : dossier du bucket « sirius » (par défaut l'id).
--    Fichiers attendus : cover.jpg/png, source.torrent, fichier.xxx.
--    p_visuel / p_torrent / p_fichier acceptent aussi une URL complète.
create or replace function public.sirius_publier_fiche(
  p_id           text,
  p_titre        text,
  p_categorie    text    default 'Jeu vidéo',
  p_description  text    default '',
  p_niveau       int     default 1,   -- 1 Basic, 2 Plus, 3 Max
  p_position     int     default 1,
  p_a_la_une     boolean default false,
  p_dossier      text    default null,
  p_visuel       text    default null,
  p_torrent      text    default null,
  p_fichier      text    default null,
  p_taille       bigint  default null
) returns public.catalogue
language plpgsql
security definer
set search_path = public, storage
as $$
declare
  v_base    text := rtrim(coalesce(
                     (select r.base_url from public.sirius_reglages r where r.id = 1),
                     'https://bihdcohcjnzdtfeisfwj.supabase.co'), '/')
                   || '/storage/v1/object/public/sirius/';
  v_dossier text := coalesce(nullif(p_dossier, ''), nullif(p_id, ''));
  v_visuel  text;
  v_torrent text;
  v_fichier text;
  v_fiche   public.catalogue;
begin
  if coalesce(btrim(p_id), '') = '' or coalesce(btrim(p_titre), '') = '' then
    raise exception 'id et titre sont obligatoires';
  end if;

  if coalesce(p_niveau, 1) not between 1 and 3 then
    raise exception 'niveau doit valoir 1, 2 ou 3';
  end if;

  -- URL laissée telle quelle si elle commence par http, sinon construite.
  v_visuel  := case when p_visuel  like 'http%' then p_visuel
                    when p_visuel  is null then v_base || v_dossier || '/cover.jpg'
                    else v_base || v_dossier || '/' || p_visuel end;
  v_torrent := case when p_torrent like 'http%' then p_torrent
                    when p_torrent is null then v_base || v_dossier || '/source.torrent'
                    else v_base || v_dossier || '/' || p_torrent end;
  v_fichier := case when p_fichier like 'http%' then p_fichier
                    when p_fichier is null then null
                    else v_base || v_dossier || '/' || p_fichier end;

  insert into public.catalogue as c
    (id, title, category, description, cover_url, torrent_url, file_url,
     file_size_bytes, featured, niveau, position)
  values
    (p_id, btrim(p_titre), coalesce(nullif(btrim(p_categorie), ''), 'Jeu vidéo'),
     coalesce(p_description, ''), v_visuel, v_torrent, v_fichier, p_taille,
     coalesce(p_a_la_une, false), coalesce(p_niveau, 1), coalesce(p_position, 1))
  on conflict (id) do update
    set title           = excluded.title,
        category        = coalesce(excluded.category, c.category),
        description     = coalesce(excluded.description, c.description),
        cover_url       = coalesce(excluded.cover_url, c.cover_url),
        torrent_url     = coalesce(excluded.torrent_url, c.torrent_url),
        file_url        = coalesce(excluded.file_url, c.file_url),
        file_size_bytes = coalesce(excluded.file_size_bytes, c.file_size_bytes),
        featured        = excluded.featured,
        niveau          = excluded.niveau,
        position        = excluded.position
  returning * into v_fiche;

  return v_fiche;
end;
$$;

-- b) Supprimer une fiche ET ses fichiers : le client ne la voit plus.
create or replace function public.sirius_supprimer_fiche(p_id text)
returns integer
language plpgsql
security definer
set search_path = public, storage
as $$
declare
  v_supprimees integer := 0;
begin
  delete from public.catalogue where id = p_id;
  get diagnostics v_supprimees = row_count;

  delete from storage.objects
   where bucket_id = 'sirius'
     and (name = p_id or name like p_id || '/%');

  return v_supprimees;
end;
$$;

-- c) Retirer les fonctions des rôles publics : éditeur SQL uniquement.
revoke all on function public.sirius_publier_fiche(
  text, text, text, text, int, int, boolean, text, text, text, text, bigint
) from public, anon, authenticated;

revoke all on function public.sirius_supprimer_fiche(text) from public, anon, authenticated;

-- d) Sécurité : aucune politique d'écriture publique sur les données.
drop policy if exists "catalogue ecriture anon"  on public.catalogue;
drop policy if exists "catalogue ecriture admin" on public.catalogue;
drop policy if exists "catalogue ecriture"       on public.catalogue;
drop policy if exists "sirius ecriture anon"     on storage.objects;
drop policy if exists "sirius ecriture admin"    on storage.objects;
drop policy if exists "sirius ecriture"          on storage.objects;

notify pgrst, 'reload schema';


-- =====================================================================
--  8. VÉRIFICATIONS — trois tableaux à lire après exécution
-- =====================================================================

-- a) Le stockage : une ligne, public = true.
select id, public from storage.buckets where id = 'sirius';

-- b) Les trois tables, avec RLS activé (rowsecurity = true partout).
select tablename, rowsecurity
  from pg_tables
 where schemaname = 'public'
   and tablename in ('catalogue', 'abonnements', 'liens_paiement')
 order by tablename;

-- c) Les politiques en place : lecture seule, pas d'écriture publique.
select tablename, policyname, roles, cmd
  from pg_policies
 where schemaname = 'public'
 order by tablename, policyname;


-- =====================================================================
--  APRÈS L'EXÉCUTION — gestes uniques
--
--  1) Authentication → Providers → Email : activé.
--  2) Authentication → Providers → Email → « Confirm e-mail » : désactivé
--     pour tester sans attendre un e-mail.
--  3) Liens SumUp, si vous vendez des accès :
--     insert into public.liens_paiement (niveau, url, libelle) values
--       (1, 'https://pay.sumup.com/b2c/XXXXXXXX', 'Basic — petits jeux'),
--       (2, 'https://pay.sumup.com/b2c/YYYYYYYY', 'Plus — petits et moyens jeux'),
--       (3, 'https://pay.sumup.com/b2c/ZZZZZZZZ', 'Max — tous les jeux')
--     on conflict (niveau) do update
--       set url = excluded.url, libelle = excluded.libelle;
--  4) Project Settings → API : copier la clé « service_role » et la coller
--     dans SIRIUSAdmin.exe, puis « Tester la connexion ».
--
--  GESTES COURANTS
--
--  Publier un jeu en SQL (fichiers déjà déposés dans sirius/<id>/) :
--    select public.sirius_publier_fiche(
--             p_id => 'mon-jeu', p_titre => 'Mon jeu',
--             p_description => 'Description.', p_niveau => 1,
--             p_position => 1, p_a_la_une => true);
--
--  Modifier : rappeler la même fonction avec le même id et seulement les
--  champs à changer (les fichiers déjà publiés sont conservés).
--
--  Supprimer :
--    select public.sirius_supprimer_fiche('mon-jeu');
--
--  Activer un abonnement après paiement :
--    update public.abonnements
--       set statut = 'actif', niveau = 3, fin = now() + interval '30 days'
--     where lower(email) = lower('client@exemple.fr');
--
--  Prolonger sans écraser la date existante :
--    update public.abonnements
--       set statut = 'actif',
--           fin = greatest(coalesce(fin, now()), now()) + interval '30 days'
--     where lower(email) = lower('client@exemple.fr');
--
--  Couper un accès :
--    update public.abonnements set statut = 'inactif'
--     where lower(email) = lower('client@exemple.fr');
--
--  Voir les comptes :
--    select a.email, a.statut, a.niveau, a.fin, a.maj, u.created_at as inscrit_le
--      from public.abonnements a
--      join auth.users u on u.id = a.user_id
--     order by u.created_at desc;
--
--  Contrôler ce que le client recevra :
--    select id, title, niveau, featured, position,
--           cover_url is not null as visuel,
--           torrent_url is not null as torrent,
--           file_url is not null as fichier_direct
--      from public.catalogue
--     order by position, created_at desc;
-- =====================================================================
