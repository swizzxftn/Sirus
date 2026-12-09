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

-- L'administrateur écrit directement dans la table : la politique RLS
-- « abonnement ecriture admin » filtre les autres comptes.
grant update (statut, niveau, fin) on public.abonnements to authenticated;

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

-- Les trois liens de paiement du site (1 €, 3 €, 5 €).
insert into public.liens_paiement (niveau, url, libelle) values
  (1, 'https://pay.sumup.com/r/s/QRZKNIF3', 'Basic — 1 €/mois'),
  (2, 'https://pay.sumup.com/r/s/QDJPZH8N', 'Plus — 3 €/mois'),
  (3, 'https://pay.sumup.com/r/s/QLFFIHLN', 'Max — 5 €/mois')
on conflict (niveau) do update
  set url = excluded.url, libelle = excluded.libelle;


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
--  9. SITE WEB — mêmes comptes que l'application
--
--  Le site (dossier site/) parle à CE projet Supabase avec la clé
--  « anon », et utilise deux noms de tables : profiles et subscriptions.
--  On les expose ici comme des vues sur les tables de l'application :
--
--      profiles.id            = auth.users.id      (le même compte)
--      profiles.display_name  = pseudo
--      profiles.role          = 'user' ou 'admin'
--      subscriptions.plan     = basic / plus / max  → niveau 1 / 2 / 3
--      subscriptions.status   = active / inactive   → statut actif / inactif
--      subscriptions.expires_at                     → fin
--
--  Un compte créé sur le site se connecte donc dans l'application, et un
--  abonnement validé ici ouvre les jeux du palier correspondant.
-- =====================================================================

-- 9.1 Table réelle des profils (la vue publique porte le nom « profiles »).
create table if not exists public.profils (
  id           uuid primary key references auth.users (id) on delete cascade,
  email        text,
  display_name text,
  role         text not null default 'user' check (role in ('user', 'admin')),
  created_at   timestamptz not null default now()
);

alter table public.profils add column if not exists email        text;
alter table public.profils add column if not exists display_name text;
alter table public.profils add column if not exists role         text not null default 'user';
alter table public.profils add column if not exists created_at   timestamptz not null default now();

alter table public.profils enable row level security;

-- 9.2 « Suis-je administrateur ? » — fonction sûre, sans récursion RLS.
create or replace function public.sirius_est_admin()
returns boolean
language sql
stable
security definer
set search_path = public
as $$
  select exists (
    select 1 from public.profils p
     where p.id = auth.uid()
       and p.role = 'admin'
  );
$$;

revoke all on function public.sirius_est_admin() from public, anon;
grant execute on function public.sirius_est_admin() to authenticated;

-- =====================================================================
--  9.3 COMMANDES — confirmation de paiement SumUp
--  Le numéro (reference) est fabriqué par le site : SIR-XXXXXX.
--  Le client y colle le code de transaction de son reçu SumUp ; vous
--  vérifiez ce code dans SumUp puis validez la commande depuis l'admin.
-- =====================================================================
create table if not exists public.commandes (
  id         bigint generated by default as identity primary key,
  reference  text not null unique,
  user_id    uuid references auth.users(id) on delete set null,
  email      text,
  plan       text check (plan in ('basic','plus','max')),
  montant    numeric(10,2),
  code_sumup text,
  etat       text not null default 'a_verifier'
             check (etat in ('a_verifier','paye','valide','refuse')),
  created_at timestamptz not null default now()
);

create index if not exists commandes_etat_idx on public.commandes (etat, created_at desc);

alter table public.commandes enable row level security;

-- Le client dépose sa commande (uniquement pour lui-même).
drop policy if exists "commandes depot client" on public.commandes;
create policy "commandes depot client"
  on public.commandes for insert
  to authenticated
  with check (user_id = auth.uid());

-- Le client relit ses propres commandes ; l'admin voit tout.
drop policy if exists "commandes lecture" on public.commandes;
create policy "commandes lecture"
  on public.commandes for select
  to authenticated
  using (user_id = auth.uid() or public.sirius_est_admin());

-- Seul l'admin change l'état (valide / refuse / paye).
drop policy if exists "commandes maj admin" on public.commandes;
create policy "commandes maj admin"
  on public.commandes for update
  to authenticated
  using (public.sirius_est_admin())
  with check (public.sirius_est_admin());

-- Seul l'admin supprime.
drop policy if exists "commandes suppression admin" on public.commandes;
create policy "commandes suppression admin"
  on public.commandes for delete
  to authenticated
  using (public.sirius_est_admin());

grant select, insert on public.commandes to authenticated;
grant usage, select on all sequences in schema public to authenticated;


-- 9.4 Politiques : chacun voit son profil, l'administrateur voit tout.
drop policy if exists "profil lecture" on public.profils;
create policy "profil lecture"
  on public.profils for select
  to authenticated
  using (id = auth.uid() or public.sirius_est_admin());

drop policy if exists "profil creation" on public.profils;
create policy "profil creation"
  on public.profils for insert
  to authenticated
  with check (id = auth.uid());

drop policy if exists "profil modification" on public.profils;
create policy "profil modification"
  on public.profils for update
  to authenticated
  using (id = auth.uid() or public.sirius_est_admin())
  with check (id = auth.uid() or public.sirius_est_admin());

drop policy if exists "profil suppression" on public.profils;
create policy "profil suppression"
  on public.profils for delete
  to authenticated
  using (public.sirius_est_admin());

-- 9.5 Garde-fous : le rôle et l'e-mail ne se changent pas soi-même.
create or replace function public.sirius_profil_garde()
returns trigger
language plpgsql
security definer
set search_path = public
as $$
begin
  if new.id <> old.id then
    raise exception 'L''identifiant du profil est immuable.';
  end if;

  -- auth.uid() est nul hors session utilisateur (éditeur SQL, clé
  -- service_role) : c'est le propriétaire du projet, il a tous les droits.
  if auth.uid() is not null and not public.sirius_est_admin() then
    if new.role is distinct from old.role then
      raise exception 'Seul un administrateur peut changer le rôle d''un compte.';
    end if;

    new.email := old.email;
  end if;

  return new;
end;
$$;

drop trigger if exists sirius_profil_garde on public.profils;
create trigger sirius_profil_garde
  before update on public.profils
  for each row execute function public.sirius_profil_garde();

-- 9.6 Vue « profiles » attendue par le site (droits du visiteur + RLS).
create or replace view public.profiles
with (security_invoker = true) as
select id, email, display_name, role, created_at
  from public.profils;

grant select, insert, update, delete on public.profiles to authenticated;
grant select, insert, update, delete on public.profils to authenticated;

-- 9.7 Création automatique du profil à l'inscription (site comme application).
create or replace function public.sirius_nouveau_profil()
returns trigger
language plpgsql
security definer
set search_path = public
as $$
begin
  insert into public.profils (id, email, display_name)
  values (
    new.id,
    new.email,
    coalesce(nullif(new.raw_user_meta_data ->> 'display_name', ''),
             nullif(split_part(coalesce(new.email, ''), '@', 1), ''),
             'Compte SIRIUS'))
  on conflict (id) do nothing;

  return new;
end;
$$;

-- Recopie de l'e-mail quand il change côté Auth.
create or replace function public.sirius_profil_maj_email()
returns trigger
language plpgsql
security definer
set search_path = public
as $$
begin
  update public.profils set email = new.email where id = new.id;
  return new;
end;
$$;

do $bloc$
begin
  drop trigger if exists sirius_profil_creation on auth.users;
  create trigger sirius_profil_creation
    after insert on auth.users
    for each row execute function public.sirius_nouveau_profil();

  -- L'e-mail change côté Auth : on recopie dans le profil.
  drop trigger if exists sirius_profil_email on auth.users;
  create trigger sirius_profil_email
    after update of email on auth.users
    for each row execute function public.sirius_profil_maj_email();
exception
  when insufficient_privilege then
    raise notice 'Déclencheurs auth.users non créés (droits insuffisants) : les profils existants sont quand même rattrapés par le script.';
end;
$bloc$;

-- 9.8 Rattrapage : les comptes créés avant ce script reçoivent leur profil.
insert into public.profils (id, email, display_name)
select u.id,
       u.email,
       coalesce(nullif(u.raw_user_meta_data ->> 'display_name', ''),
                nullif(split_part(coalesce(u.email, ''), '@', 1), ''),
                'Compte SIRIUS')
  from auth.users u
on conflict (id) do nothing;

update public.profils p
   set email = u.email
  from auth.users u
 where u.id = p.id
   and (p.email is null or p.email <> u.email);

-- 9.9 L'administrateur du site peut lire et modifier tous les abonnements.
drop policy if exists "abonnement lecture admin" on public.abonnements;
create policy "abonnement lecture admin"
  on public.abonnements for select
  to authenticated
  using (public.sirius_est_admin());

drop policy if exists "abonnement ecriture admin" on public.abonnements;
create policy "abonnement ecriture admin"
  on public.abonnements for all
  to authenticated
  using (public.sirius_est_admin())
  with check (public.sirius_est_admin());

-- 9.10 Vue « subscriptions » attendue par le site.
create or replace view public.subscriptions
with (security_invoker = true) as
select user_id,
       case niveau when 3 then 'max' when 2 then 'plus' else 'basic' end as plan,
       case when statut = 'actif' then 'active' else 'inactive' end   as status,
       fin                                                            as expires_at,
       maj                                                            as updated_at
  from public.abonnements;

grant select, insert, update, delete on public.subscriptions to authenticated;

-- 9.11 Écriture depuis le site.
--      L'administrateur peut tout faire. Un client peut enregistrer SA
--      demande de plan, mais le statut reste « inactif » : seule une
--      activation par paiement (ou par l'administrateur) ouvre l'accès.
--      Sans cela, n'importe qui s'offrirait un abonnement Max gratuitement.
create or replace function public.sirius_abonnement_depuis_site()
returns trigger
language plpgsql
security definer
set search_path = public
as $$
declare
  v_admin  boolean := public.sirius_est_admin();
  v_cible  uuid    := coalesce(new.user_id, auth.uid());
  v_niveau int     := case lower(coalesce(new.plan, 'basic'))
                        when 'max'  then 3
                        when 'plus' then 2
                        else 1
                      end;
  v_statut text    := case when lower(coalesce(new.status, 'inactive')) = 'active'
                           then 'actif' else 'inactif'
                      end;
begin
  if v_cible is null then
    raise exception 'Aucun compte associé à cette demande d''abonnement.';
  end if;

  if not v_admin and v_cible <> auth.uid() then
    raise exception 'Vous ne pouvez pas modifier l''abonnement d''un autre compte.';
  end if;

  if not v_admin and tg_op = 'UPDATE' then
    -- Un client ne peut pas s'activer lui-même ni changer sa date de fin.
    -- Il peut en revanche résilier : actif → inactif, jamais l'inverse.
    v_statut := (select a.statut
                   from public.abonnements a
                  where a.user_id = v_cible);

    if v_statut = 'actif' and lower(coalesce(new.status, '')) = 'inactive' then
      v_statut := 'inactif';
    end if;

    new.expires_at := (select a.fin
                         from public.abonnements a
                        where a.user_id = v_cible);
  end if;

  insert into public.abonnements as a (user_id, email, statut, niveau, fin, maj)
  values (v_cible,
          (select u.email from auth.users u where u.id = v_cible),
          v_statut,
          v_niveau,
          new.expires_at,
          now())
  on conflict (user_id) do update
    set email  = coalesce(excluded.email, a.email),
        niveau = excluded.niveau,
        statut = case when v_admin then excluded.statut else v_statut end,
        fin    = case when v_admin then excluded.fin    else a.fin    end,
        maj    = now();

  return new;
end;
$$;

drop trigger if exists sirius_abonnement_site_insert on public.subscriptions;
create trigger sirius_abonnement_site_insert
  instead of insert on public.subscriptions
  for each row execute function public.sirius_abonnement_depuis_site();

drop trigger if exists sirius_abonnement_site_update on public.subscriptions;
create trigger sirius_abonnement_site_update
  instead of update on public.subscriptions
  for each row execute function public.sirius_abonnement_depuis_site();

-- 9.12 Suppression d'un compte depuis l'administrateur du site.
create or replace function public.sirius_profile_suppression()
returns trigger
language plpgsql
security definer
set search_path = public
as $$
begin
  if not public.sirius_est_admin() then
    raise exception 'Seul un administrateur peut supprimer un compte.';
  end if;

  delete from public.profils where id = old.id;
  delete from public.abonnements where user_id = old.id;
  delete from auth.users where id = old.id;

  return old;
end;
$$;

drop trigger if exists sirius_profile_suppression on public.profiles;
create trigger sirius_profile_suppression
  instead of delete on public.profiles
  for each row execute function public.sirius_profile_suppression();


-- 9.14 Modification d'un abonnement par l'administrateur du site.
--      Le site appelle cette fonction (sb.rpc) plutôt que d'écrire dans la
--      vue `subscriptions` : un seul chemin, dates en ISO, erreurs claires.
create or replace function public.sirius_admin_definir_plan(
  p_user   uuid,
  p_plan   text,
  p_statut text default 'actif',
  p_fin    timestamptz default null
)
returns public.abonnements
language plpgsql
security definer
set search_path = public
as $adminplan$
declare
  v_niveau int  := case lower(coalesce(p_plan, 'basic'))
                     when 'max'  then 3
                     when 'plus' then 2
                     else 1
                   end;
  v_statut text := case when lower(coalesce(p_statut, 'actif')) in ('active', 'actif')
                        then 'actif' else 'inactif' end;
  ligne public.abonnements;
begin
  if not public.sirius_est_admin() then
    raise exception 'Seul un administrateur peut modifier un abonnement.';
  end if;

  if p_user is null then
    raise exception 'Compte manquant.';
  end if;

  insert into public.abonnements (user_id, email, statut, niveau, fin, maj)
  select p_user, u.email, v_statut, v_niveau, p_fin, now()
    from auth.users u
   where u.id = p_user
  on conflict (user_id) do update
     set statut = excluded.statut,
         niveau = excluded.niveau,
         fin    = excluded.fin,
         email  = coalesce(excluded.email, public.abonnements.email),
         maj    = now()
  returning * into ligne;

  return ligne;
end;
$adminplan$;

revoke all on function public.sirius_admin_definir_plan(uuid, text, text, timestamptz) from public, anon;
grant execute on function public.sirius_admin_definir_plan(uuid, text, text, timestamptz) to authenticated;

notify pgrst, 'reload schema';

-- 9.13 Pour vous donner le rôle d'administrateur (une fois, adaptez l'e-mail) :
-- update public.profils
--    set role = 'admin'
--  where id = (select id from auth.users where lower(email) = lower('lukapagnoux3@gmail.com'));

notify pgrst, 'reload schema';


-- =====================================================================
--  10. PAIEMENT PAR CARTE — activation automatique après encaissement
-- =====================================================================
--  Appelée UNIQUEMENT par la fonction Vercel api/checkout-status.js, avec la
--  clé service_role, après vérification du paiement auprès de SumUp.
--  Elle est révoquée pour anon et authenticated : un visiteur ne peut donc
--  pas s'ouvrir un abonnement depuis la console du navigateur.
-- =====================================================================
create or replace function public.sirius_activer_abonnement(
  p_user  uuid,
  p_plan  text,
  p_jours int default 31
)
returns void
language plpgsql
security definer
set search_path = public
as $fonction$
declare
  v_niveau int := case lower(coalesce(p_plan, 'basic'))
                    when 'max'  then 3
                    when 'plus' then 2
                    else 1
                  end;
begin
  if p_user is null then
    raise exception 'compte manquant';
  end if;

  insert into public.abonnements (user_id, email, statut, niveau, fin)
  select p_user,
         u.email,
         'actif',
         v_niveau,
         case when v_niveau > 1
              then now() + make_interval(days => greatest(coalesce(p_jours, 31), 1))
              else null
         end
    from auth.users u
   where u.id = p_user
  on conflict (user_id) do update
     set statut = 'actif',
         niveau = excluded.niveau,
         fin    = excluded.fin,
         email  = coalesce(excluded.email, public.abonnements.email),
         maj    = now();
end;
$fonction$;

revoke all on function public.sirius_activer_abonnement(uuid, text, int) from public;
revoke all on function public.sirius_activer_abonnement(uuid, text, int) from anon, authenticated;
grant execute on function public.sirius_activer_abonnement(uuid, text, int) to service_role;

-- Vérification rapide après un paiement de test :
--   select a.email, a.statut, a.niveau, a.fin
--     from public.abonnements a order by a.maj desc limit 5;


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


-- =====================================================================
--  11. ADMINISTRATEUR — lukapagnoux3@gmail.com
--  À exécuter APRÈS avoir créé le compte (site → Créer un compte, ou
--  Authentication → Users → Add user). Le script est sans effet si le
--  compte n'existe pas encore : relancez-le après l'inscription.
-- =====================================================================
insert into public.profils (id, email, display_name, role)
select u.id,
       u.email,
       coalesce(nullif(split_part(u.email, '@', 1), ''), 'Administrateur'),
       'admin'
  from auth.users u
 where lower(u.email) = lower('lukapagnoux3@gmail.com')
on conflict (id) do update
  set role  = 'admin',
      email = coalesce(excluded.email, public.profils.email);

-- Contrôle : doit renvoyer une ligne avec role = admin.
select p.id, p.email, p.role, p.created_at
  from public.profils p
 where lower(p.email) = lower('lukapagnoux3@gmail.com');

-- =====================================================================
--  12. CODES D'ACTIVATION — l'administrateur crée, le client active
--  Un code = une formule + une durée + un nombre d'utilisations.
--  Le client le saisit dans son compte sur le site : l'abonnement s'ouvre
--  immédiatement, sans paiement.
-- =====================================================================
create table if not exists public.codes_acces (
  code       text primary key,
  plan       text not null default 'basic' check (plan in ('basic', 'plus', 'max')),
  jours      int  not null default 30 check (jours between 1 and 3650),
  usages_max int  not null default 1 check (usages_max between 1 and 1000),
  usages     int  not null default 0,
  expire_le  timestamptz,
  actif      boolean not null default true,
  cree_le    timestamptz not null default now(),
  cree_par   uuid,
  note       text
);

create index if not exists codes_acces_actif_idx on public.codes_acces (actif, cree_le desc);

alter table public.codes_acces enable row level security;

drop policy if exists "codes admin lecture" on public.codes_acces;
create policy "codes admin lecture"
  on public.codes_acces for select
  to authenticated
  using (public.sirius_est_admin());

drop policy if exists "codes admin ecriture" on public.codes_acces;
create policy "codes admin ecriture"
  on public.codes_acces for all
  to authenticated
  using (public.sirius_est_admin())
  with check (public.sirius_est_admin());

grant select, insert, update, delete on public.codes_acces to authenticated;


-- Fabrication d'un code : SIRUS-XXXX-XXXX, sans caractères ambigus.
create or replace function public.sirius_creer_code(
  p_plan   text,
  p_jours  int default 30,
  p_usages int default 1,
  p_expire timestamptz default null,
  p_note   text default null
)
returns text
language plpgsql
security definer
set search_path = public
as $code$
declare
  v_alphabet constant text := 'ABCDEFGHJKLMNPQRSTUVWXYZ23456789';
  v_code  text;
  v_essai int := 0;
begin
  if not public.sirius_est_admin() then
    raise exception 'Seul un administrateur peut créer un code.';
  end if;

  if lower(coalesce(p_plan, 'basic')) not in ('basic', 'plus', 'max') then
    raise exception 'Formule inconnue : %', p_plan;
  end if;

  loop
    v_essai := v_essai + 1;

    v_code := 'SIRUS-';
    for i in 1..4 loop
      v_code := v_code || substr(v_alphabet, 1 + floor(random() * length(v_alphabet))::int, 1);
    end loop;
    v_code := v_code || '-';
    for i in 1..4 loop
      v_code := v_code || substr(v_alphabet, 1 + floor(random() * length(v_alphabet))::int, 1);
    end loop;

    begin
      insert into public.codes_acces (code, plan, jours, usages_max, expire_le, cree_par, note)
      values (upper(v_code), lower(p_plan), greatest(coalesce(p_jours, 30), 1),
              greatest(coalesce(p_usages, 1), 1), p_expire, auth.uid(), p_note);
      return upper(v_code);
    exception
      when unique_violation then
        if v_essai >= 20 then
          raise exception 'Impossible de générer un code unique, réessayez.';
        end if;
    end;
  end loop;
end;
$code$;

revoke all on function public.sirius_creer_code(text, int, int, timestamptz, text) from public, anon;
grant execute on function public.sirius_creer_code(text, int, int, timestamptz, text) to authenticated;


-- Utilisation d'un code par le client connecté.
create or replace function public.sirius_utiliser_code(p_code text)
returns table (plan text, niveau int, jours int, fin timestamptz)
language plpgsql
security definer
set search_path = public
as $use$
declare
  v_code   text := upper(btrim(coalesce(p_code, '')));
  v_ligne  public.codes_acces;
  v_niveau int;
  v_fin    timestamptz;
begin
  if auth.uid() is null then
    raise exception 'Connectez-vous pour activer un code.';
  end if;

  if v_code = '' then
    raise exception 'Code vide.';
  end if;

  select * into v_ligne
    from public.codes_acces c
   where c.code = v_code
     for update;

  if not found then
    raise exception 'Code inconnu.';
  end if;

  if not v_ligne.actif then
    raise exception 'Ce code a été désactivé.';
  end if;

  if v_ligne.expire_le is not null and v_ligne.expire_le < now() then
    raise exception 'Ce code a expiré.';
  end if;

  if v_ligne.usages >= v_ligne.usages_max then
    raise exception 'Ce code a déjà été utilisé.';
  end if;

  v_niveau := case v_ligne.plan when 'max' then 3 when 'plus' then 2 else 1 end;
  v_fin    := greatest(coalesce(
                (select a.fin from public.abonnements a where a.user_id = auth.uid()),
                now()), now()) + make_interval(days => v_ligne.jours);

  update public.codes_acces
     set usages = usages + 1
   where code = v_code;

  insert into public.abonnements (user_id, email, statut, niveau, fin, maj)
  select auth.uid(), u.email, 'actif', v_niveau, v_fin, now()
    from auth.users u
   where u.id = auth.uid()
  on conflict (user_id) do update
     set statut = 'actif',
         niveau = greatest(public.abonnements.niveau, excluded.niveau),
         fin    = excluded.fin,
         email  = coalesce(excluded.email, public.abonnements.email),
         maj    = now();

  return query select v_ligne.plan, v_niveau, v_ligne.jours, v_fin;
end;
$use$;

revoke all on function public.sirius_utiliser_code(text) from public, anon;
grant execute on function public.sirius_utiliser_code(text) to authenticated;

notify pgrst, 'reload schema';

-- =====================================================================
--  13. CANAL DE MISE À JOUR — le launcher se met à jour tout seul
--  La CI dépose l'exécutable dans un bucket public et décrit la version
--  ici. Le launcher lit cette table au démarrage, télécharge en silence,
--  puis remplace son exécutable à la fermeture.
-- =====================================================================
create table if not exists public.versions (
  version   text primary key,
  url       text not null,
  sha256    text,
  notes     text,
  publie_le timestamptz not null default now()
);

alter table public.versions enable row level security;

drop policy if exists "versions lecture publique" on public.versions;
create policy "versions lecture publique"
  on public.versions for select
  to anon, authenticated
  using (true);

grant select on public.versions to anon, authenticated;

-- Le bucket qui sert les fichiers. Créé par la CI s'il manque ; cette ligne
-- garantit qu'il existe même sans secret configuré.
insert into storage.buckets (id, name, public)
values ('mises-a-jour', 'mises-a-jour', true)
on conflict (id) do update set public = true;

drop policy if exists "mises-a-jour lecture publique" on storage.objects;
create policy "mises-a-jour lecture publique"
  on storage.objects for select
  to anon, authenticated
  using (bucket_id = 'mises-a-jour');

notify pgrst, 'reload schema';

-- =====================================================================
--  14. CONNEXION D'UN ORDINATEUR PAR QR CODE
--  Le PC crée une demande (un code), affiche un QR ; le téléphone, déjà
--  connecté, scanne ce code et y dépose sa session ; le PC la récupère.
--  Sans cette section, le bouton « Se connecter avec un QR code » du site
--  ne peut pas aboutir.
-- =====================================================================
create table if not exists public.sirus_paires (
  code             text primary key,
  etat             text not null default 'attente',   -- attente | prete
  acces            text,
  rafraichissement text,
  cree_le          timestamptz not null default now()
);

alter table public.sirus_paires enable row level security;

grant select, insert, update, delete on public.sirus_paires to anon, authenticated;

drop policy if exists "paires_creer" on public.sirus_paires;
create policy "paires_creer" on public.sirus_paires
  for insert to anon, authenticated
  with check (etat = 'attente' and acces is null);

drop policy if exists "paires_lire" on public.sirus_paires;
create policy "paires_lire" on public.sirus_paires
  for select to anon, authenticated
  using (cree_le > now() - interval '3 minutes');

drop policy if exists "paires_deposer" on public.sirus_paires;
create policy "paires_deposer" on public.sirus_paires
  for update to authenticated
  using (cree_le > now() - interval '3 minutes')
  with check (etat = 'prete' and cree_le > now() - interval '3 minutes');

drop policy if exists "paires_supprimer" on public.sirus_paires;
create policy "paires_supprimer" on public.sirus_paires
  for delete to anon, authenticated
  using (true);

create index if not exists sirus_paires_cree_le on public.sirus_paires (cree_le);

notify pgrst, 'reload schema';
-- =====================================================================
--  15. ÉTATS DE COMMANDE — attente, en cours, validée, refusée
--  Les commandes numérotées ouvertes depuis les formules du site utilisent
--  deux états que la contrainte d'origine ne prévoyait pas.
-- =====================================================================
alter table public.commandes drop constraint if exists commandes_etat_check;

alter table public.commandes add constraint commandes_etat_check
  check (etat in ('attente','en_cours','a_verifier','paye','valide','refuse'));

notify pgrst, 'reload schema';
