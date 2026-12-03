-- =====================================================================
--  SIRIUS — installation complète de la base (le seul script à exécuter)
--
--  OÙ    : Supabase → SQL Editor → New query → coller tout → Run.
--  SÛRETÉ: idempotent. Le relancer ne détruit aucune donnée et ne casse
--          aucune politique existante.
--  PORTÉE: catalogue, stockage, comptes, abonnements, liens de paiement.
--
--  Les comptes ne sont pas créés ici : ils vivent dans auth.users, géré
--  par Supabase Auth (page « Créer un compte » de l'application).
-- =====================================================================


-- =====================================================================
--  1. CATALOGUE — une ligne par jeu
-- =====================================================================
create table if not exists public.catalogue (
  id              text primary key,
  title           text not null,
  category        text,
  description     text,
  cover_url       text,           -- visuel (bucket « sirius »)
  torrent_url     text,           -- fichier .torrent
  file_url        text,           -- ou téléchargement direct HTTPS
  size_bytes      bigint,
  file_size_bytes bigint,
  featured        boolean default false,
  niveau          int default 1,  -- 1 petits jeux, 2 + moyens, 3 tous
  position        int default 0,
  created_at      timestamptz default now()
);

-- Colonnes ajoutées par les versions suivantes (table déjà existante).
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

-- Lecture publique : le client lit le catalogue avant connexion (rôle anon)
-- comme après connexion (rôle authenticated). Les deux doivent passer.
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
--  3. ABONNEMENTS — une ligne par compte
-- =====================================================================
create table if not exists public.abonnements (
  user_id uuid primary key references auth.users (id) on delete cascade,
  email   text,
  statut  text not null default 'inactif',  -- 'actif' ou 'inactif'
  niveau  int  not null default 1,          -- 1 petits, 2 + moyens, 3 tous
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

-- Chaque compte ne lit que sa propre ligne.
-- Aucune politique d'écriture : seul le propriétaire du projet (SQL Editor,
-- tableau de bord ou clé service_role) peut activer ou prolonger un accès.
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

-- Date de modification tenue à jour automatiquement.
create or replace function public.sirius_abonnement_maj()
returns trigger
language plpgsql
as $$
begin
  new.maj := now();
  return new;
end;
$$;

drop trigger if exists sirius_abonnement_maj on public.abonnements;
create trigger sirius_abonnement_maj
  before update on public.abonnements
  for each row execute function public.sirius_abonnement_maj();

-- Rattrapage : les comptes créés avant ce script reçoivent leur ligne.
insert into public.abonnements (user_id, email, statut, niveau)
select u.id, u.email, 'inactif', 1
  from auth.users u
on conflict (user_id) do nothing;

-- Remise à niveau des valeurs aberrantes (niveau hors 1–3, statut vide).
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
--  5. RECHARGE DU CACHE DE L'API
--     Sans cette ligne, PostgREST répond « PGRST204 : column not found »
--     alors que la colonne existe.
-- =====================================================================
notify pgrst, 'reload schema';


-- =====================================================================
--  6. ADMINISTRATEURS — qui a le droit d'écrire le catalogue
--
--  SIRIUSAdmin.exe se connecte avec un compte Supabase normal (e-mail +
--  mot de passe) puis vérifie que ce compte figure dans public.admins.
--  Les politiques ci-dessous donnent l'écriture du catalogue et du bucket
--  à ces seuls comptes : la clé publique « anon » ne peut toujours rien
--  écrire, et aucune clé « service_role » ne circule dans l'application.
-- =====================================================================
create table if not exists public.admins (
  user_id uuid primary key references auth.users (id) on delete cascade,
  ajoute  timestamptz not null default now()
);

alter table public.admins enable row level security;

drop policy if exists "admin se reconnait" on public.admins;
create policy "admin se reconnait"
  on public.admins for select
  to authenticated
  using (auth.uid() = user_id);

grant select on public.admins to authenticated;

-- Écriture du catalogue réservée aux administrateurs.
drop policy if exists "catalogue ecriture admin" on public.catalogue;
create policy "catalogue ecriture admin"
  on public.catalogue for all
  to authenticated
  using (exists (select 1 from public.admins a where a.user_id = auth.uid()))
  with check (exists (select 1 from public.admins a where a.user_id = auth.uid()));

-- Écriture du bucket réservée aux administrateurs (visuels, .torrent, fichiers).
drop policy if exists "sirius ecriture admin" on storage.objects;
create policy "sirius ecriture admin"
  on storage.objects for all
  to authenticated
  using (bucket_id = 'sirius' and exists (select 1 from public.admins a where a.user_id = auth.uid()))
  with check (bucket_id = 'sirius' and exists (select 1 from public.admins a where a.user_id = auth.uid()));

-- Aucun rôle public ne doit écrire (policies d'une version antérieure).
drop policy if exists "catalogue ecriture anon" on public.catalogue;
drop policy if exists "catalogue ecriture"      on public.catalogue;
drop policy if exists "sirius ecriture anon"    on storage.objects;
drop policy if exists "sirius ecriture"         on storage.objects;

notify pgrst, 'reload schema';

-- =====================================================================
--  APRÈS L'EXÉCUTION — trois gestes, une fois
--
--  1) Authentication → Providers → Email : activé.
--  2) Authentication → Providers → Email → « Confirm email » : désactivé
--     pour tester sans attendre un e-mail (Supabase limite l'envoi direct).
--  3) Collez vos trois liens SumUp (bloc a ci-dessous).
--  4) Créez votre compte administrateur : Authentication → Add user,
--     puis autorisez-le à écrire le catalogue (bloc j).
-- =====================================================================
--
-- a) LIENS DE PAIEMENT — remplacez les URL par celles de SumUp :
-- insert into public.liens_paiement (niveau, url, libelle) values
--   (1, 'https://pay.sumup.com/b2c/XXXXXXXX', 'Niveau 1 — petits jeux'),
--   (2, 'https://pay.sumup.com/b2c/YYYYYYYY', 'Niveau 2 — petits et moyens jeux'),
--   (3, 'https://pay.sumup.com/b2c/ZZZZZZZZ', 'Niveau 3 — tous les jeux')
-- on conflict (niveau) do update
--   set url = excluded.url, libelle = excluded.libelle;
--
-- b) ACTIVER UN ABONNEMENT APRÈS PAIEMENT :
-- update public.abonnements
--    set statut = 'actif',
--        niveau = 3,                              -- niveau acheté
--        fin    = now() + interval '30 days'      -- date de fin
--  where lower(email) = lower('client@exemple.fr');
--
-- c) PROLONGER SANS ÉCRASER LA DATE EXISTANTE :
-- update public.abonnements
--    set statut = 'actif',
--        fin = greatest(coalesce(fin, now()), now()) + interval '30 days'
--  where lower(email) = lower('client@exemple.fr');
--
-- d) COUPER UN ACCÈS :
-- update public.abonnements
--    set statut = 'inactif'
--  where lower(email) = lower('client@exemple.fr');
--
-- e) VOIR TOUS LES COMPTES ET LEUR ÉTAT :
-- select a.email, a.statut, a.niveau, a.fin, a.maj, u.created_at as inscrit_le
--   from public.abonnements a
--   join auth.users u on u.id = a.user_id
--  order by u.created_at desc;
--
-- f) VÉRIFIER QUE LA SÉCURITÉ EST EN PLACE (RLS = true partout) :
-- select tablename, rowsecurity
--   from pg_tables
--  where schemaname = 'public'
--    and tablename in ('catalogue', 'abonnements', 'liens_paiement');
--
-- g) VÉRIFIER LES POLITIQUES :
-- select tablename, policyname, roles, cmd
--   from pg_policies
--  where schemaname = 'public'
--  order by tablename, policyname;
--
-- h) ÉCRITURE DU CATALOGUE AVEC LA CLÉ PUBLIQUE « anon » — à n'activer que
--    si vous acceptez que n'importe qui modifie le catalogue. L'administration
--    normale passe par la section 7 (fonctions réservées à l'éditeur SQL) :
--    rien à décommenter pour elle.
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
--
-- i) EXEMPLE DE FICHE — équivalent manuel de la section 7 :
-- insert into public.catalogue
--   (id, title, category, description, cover_url, torrent_url, featured, niveau, position)
-- values (
--   'exemple-1',
--   'Titre de la fiche',
--   'Jeu vidéo',
--   'Description affichée dans la fiche.',
--   'https://bihdcohcjnzdtfeisfwj.supabase.co/storage/v1/object/public/sirius/exemple-1/cover.jpg',
--   'https://bihdcohcjnzdtfeisfwj.supabase.co/storage/v1/object/public/sirius/exemple-1/source.torrent',
--   true,
--   1,
--   1
-- )
-- on conflict (id) do update
--   set title = excluded.title, niveau = excluded.niveau;
--
-- j) DONNER LES DROITS D'ADMINISTRATION À UN COMPTE (celui de
--    SIRIUSAdmin.exe) :
-- insert into public.admins (user_id)
-- select id from auth.users where lower(email) = lower('vous@exemple.fr')
-- on conflict (user_id) do nothing;
--
-- k) VOIR LES ADMINISTRATEURS :
-- select a.ajoute, u.email
--   from public.admins a join auth.users u on u.id = a.user_id
--  order by a.ajoute;


-- =====================================================================
--  7. ADMINISTRATION DEPUIS LE SERVEUR (Supabase)
--
--  Voie de secours, utile sans poste Windows : les deux fonctions
--  ci-dessous publient et suppriment une fiche directement dans
--  l'éditeur SQL de Supabase, exactement comme le fait SIRIUSAdmin.exe.
--  Elles calculent l'URL publique du visuel, du .torrent et du fichier
--  direct, et purgent le stockage à la suppression.
--
--  Les fonctions sont « security definer » et retirées des rôles anon /
--  authenticated : seul le propriétaire du projet (vous, dans l'éditeur
--  SQL) peut les appeler.
-- =====================================================================

-- a) Publier ou mettre à jour une fiche.
--    p_dossier : nom du dossier dans le bucket « sirius » (par défaut l'id).
--    Les fichiers attendus dans ce dossier : cover.jpg/png, source.torrent,
--    fichier.xxx. Les arguments visuel / torrent / fichier permettent aussi
--    de coller une URL complète si les fichiers sont ailleurs.
create or replace function public.sirius_publier_fiche(
  p_id           text,
  p_titre        text,
  p_categorie    text    default 'Jeu vidéo',
  p_description  text    default '',
  p_niveau       int     default 1,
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
  v_base    text := 'https://bihdcohcjnzdtfeisfwj.supabase.co/storage/v1/object/public/sirius/';
  v_dossier text := coalesce(nullif(p_dossier, ''), p_id);
  v_visuel  text;
  v_torrent text;
  v_fichier text;
  v_fiche   public.catalogue;
begin
  if coalesce(trim(p_id), '') = '' or coalesce(trim(p_titre), '') = '' then
    raise exception 'id et titre sont obligatoires';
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
    (p_id, p_titre, coalesce(p_categorie, 'Jeu vidéo'), coalesce(p_description, ''),
     v_visuel, v_torrent, v_fichier, p_taille, coalesce(p_a_la_une, false),
     coalesce(p_niveau, 1), coalesce(p_position, 1))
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
end $$;

-- b) Supprimer une fiche ET ses fichiers : la prochaine ouverture du
--    client ne l'affiche plus (le client relit le catalogue au démarrage).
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
end $$;

-- c) Retirer les fonctions des rôles publics : elles restent réservées à
--    l'éditeur SQL (rôle postgres).
revoke all on function public.sirius_publier_fiche(
  text, text, text, text, int, int, boolean, text, text, text, text, bigint
) from public, anon, authenticated;

revoke all on function public.sirius_supprimer_fiche(text) from public, anon, authenticated;

-- ---------------------------------------------------------------------
-- MODE D'EMPLOI (les exemples sont commentés : décommentez et adaptez)
-- ---------------------------------------------------------------------
--
-- 1) Déposez les fichiers du jeu dans Storage → sirius → <id-du-jeu>/
--      cover.jpg        (visuel, 600 × 900 conseillé)
--      source.torrent   (fichier BitTorrent)
--      fichier.xxx      (facultatif : téléchargement direct)
--
-- 2) Publiez la fiche :
--
-- select public.sirius_publier_fiche(
--          p_id          => 'mon-jeu',
--          p_titre       => 'Mon jeu',
--          p_categorie   => 'Jeu vidéo',
--          p_description => 'Description affichée dans la fiche.',
--          p_niveau      => 1,
--          p_position    => 1,
--          p_a_la_une    => true
--        );
--
-- 3) Modifier une fiche déjà publiée : rappelez la fonction avec le même
--    id et seulement les champs à changer (les fichiers déjà publiés sont
--    conservés).
--
-- 4) Supprimer :
--
-- select public.sirius_supprimer_fiche('mon-jeu');
--
-- 5) Contrôler ce que le client va recevoir :
--
-- select id, title, niveau, featured, position,
--        cover_url is not null as visuel,
--        torrent_url is not null as torrent,
--        file_url is not null as fichier_direct
--   from public.catalogue
--  order by position, created_at desc;
