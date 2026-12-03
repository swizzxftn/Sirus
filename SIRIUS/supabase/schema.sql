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
  niveau          int default 1,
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
alter table public.catalogue add column if not exists niveau          int default 1;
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

-- =====================================================================
--  ABONNEMENTS
--  La table est lue par le client connecté (Supabase Auth) pour savoir si
--  le lancement des contenus est autorisé. Une ligne par utilisateur.
-- =====================================================================
create table if not exists public.abonnements (
  user_id    uuid primary key references auth.users (id) on delete cascade,
  email      text,
  statut     text not null default 'inactif',   -- 'actif' ou 'inactif'
  niveau     int not null default 1,            -- 1 petits jeux, 2 + moyens, 3 tous
  fin        timestamptz,                       -- date de fin d'abonnement
  maj        timestamptz not null default now()
);

alter table public.abonnements enable row level security;

-- Chaque utilisateur ne voit que sa propre ligne.
drop policy if exists "abonnement lecture proprietaire" on public.abonnements;
create policy "abonnement lecture proprietaire"
  on public.abonnements for select
  to authenticated
  using (auth.uid() = user_id);

-- Aucune politique d'écriture : seul le propriétaire du projet (service_role,
-- SQL Editor ou tableau de bord) peut activer un abonnement.

-- Ligne créée automatiquement à l'inscription (statut inactif).
create or replace function public.sirius_nouvel_abonne()
returns trigger
language plpgsql
security definer
as $$
begin
  insert into public.abonnements (user_id, email, statut)
  values (new.id, new.email, 'inactif')
  on conflict (user_id) do nothing;
  return new;
end;
$$;

drop trigger if exists sirius_abonnement_creation on auth.users;
create trigger sirius_abonnement_creation
  after insert on auth.users
  for each row execute function public.sirius_nouvel_abonne();

notify pgrst, 'reload schema';

-- Liens de paiement statiques par niveau (SumUp Payment Links, en secours) --
create table if not exists public.liens_paiement (
  niveau int primary key check (niveau between 1 and 3),
  url    text not null,
  libelle text
);

alter table public.liens_paiement enable row level security;

drop policy if exists "liens paiement lecture publique" on public.liens_paiement;
create policy "liens paiement lecture publique"
  on public.liens_paiement for select
  to anon, authenticated
  using (true);

-- Renseignez vos liens une fois (remplacez les URL par celles de Stripe) :
-- insert into public.liens_paiement (niveau, url, libelle) values
--   (1, 'https://pay.sumup.com/b2c/XXXXXXXX', 'Niveau 1 — petits jeux'),
--   (2, 'https://pay.sumup.com/b2c/YYYYYYYY', 'Niveau 2 — petits et moyens jeux'),
--   (3, 'https://pay.sumup.com/b2c/ZZZZZZZZ', 'Niveau 3 — tous les jeux')
-- on conflict (niveau) do update set url = excluded.url, libelle = excluded.libelle;

-- Activer un abonnement (à faire par le webhook de paiement, ou à la main) :
-- update public.abonnements
--    set statut = 'actif', niveau = 3, fin = now() + interval '1 month'
--  where email = 'client@exemple.fr';

notify pgrst, 'reload schema';

-- Paiements encaissés (SumUp) ----------------------------------------------
-- Une ligne par checkout payé : sert d'anti-doublon quand SumUp rejoue une
-- notification. Remplie par le webhook (service_role), jamais par le client.
create table if not exists public.paiements (
  checkout_id text primary key,
  user_id     uuid references auth.users (id) on delete set null,
  niveau      int,
  montant     numeric(10, 2),
  devise      text default 'EUR',
  cree        timestamptz not null default now()
);

alter table public.paiements enable row level security;

drop policy if exists "paiements lecture par son porteur" on public.paiements;
create policy "paiements lecture par son porteur"
  on public.paiements for select
  to authenticated
  using (auth.uid() = user_id);

-- Paiement en service : déployez SIRIUS/paiement sur Vercel, puis renseignez
-- SUMUP_API_KEY, SUMUP_WEBHOOK_SECRET, SUPABASE_SERVICE_ROLE et les PRIX_NIVEAU_*.
-- Le webhook active l'abonnement ; sans lui, l'activation reste manuelle :
--   update public.abonnements
--      set statut = 'actif', niveau = 2, fin = now() + interval '30 days'
--    where user_id = (select id from auth.users where email = 'client@exemple.fr');

notify pgrst, 'reload schema';
