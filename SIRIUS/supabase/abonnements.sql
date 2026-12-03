-- =====================================================================
--  SIRIUS — ce qu'il faut exécuter pour l'inscription et la connexion
--
--  Supabase → SQL Editor → New query → coller tout ce fichier → Run.
--  Le script est idempotent : le relancer ne casse rien.
--
--  À savoir : les comptes eux-mêmes ne se créent PAS ici. Ils vivent dans
--  auth.users, géré par Supabase Auth ; l'application les crée via l'API
--  d'inscription. Ce fichier ajoute seulement ce que l'application a besoin
--  de lire ensuite : la table des abonnements, sa sécurité, et la ligne
--  créée automatiquement à chaque inscription.
-- =====================================================================

-- 1. Table des abonnements : une ligne par compte ----------------------
create table if not exists public.abonnements (
  user_id    uuid primary key references auth.users (id) on delete cascade,
  email      text,
  statut     text not null default 'inactif',   -- 'actif' ou 'inactif'
  niveau     int  not null default 1,           -- 1 petits jeux, 2 + moyens, 3 tous
  fin        timestamptz,                       -- date de fin
  maj        timestamptz not null default now()
);

-- Colonnes ajoutées après coup (table déjà existante)
alter table public.abonnements add column if not exists email  text;
alter table public.abonnements add column if not exists statut text not null default 'inactif';
alter table public.abonnements add column if not exists niveau int  not null default 1;
alter table public.abonnements add column if not exists fin    timestamptz;
alter table public.abonnements add column if not exists maj    timestamptz not null default now();

-- 2. Sécurité : chacun ne lit que sa ligne -----------------------------
alter table public.abonnements enable row level security;

drop policy if exists "abonnement lecture proprietaire" on public.abonnements;
create policy "abonnement lecture proprietaire"
  on public.abonnements for select
  to authenticated
  using (auth.uid() = user_id);

-- Aucune politique d'écriture : seul le propriétaire du projet
-- (SQL Editor, tableau de bord ou service_role) peut activer un abonnement.

-- 3. Ligne créée automatiquement à l'inscription -----------------------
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

-- 4. Liens de paiement SumUp (facultatif pour l'instant) ---------------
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

-- Renseignez vos trois liens SumUp une fois :
-- insert into public.liens_paiement (niveau, url, libelle) values
--   (1, 'https://pay.sumup.com/b2c/XXXXXXXX', 'Niveau 1 — petits jeux'),
--   (2, 'https://pay.sumup.com/b2c/YYYYYYYY', 'Niveau 2 — petits et moyens jeux'),
--   (3, 'https://pay.sumup.com/b2c/ZZZZZZZZ', 'Niveau 3 — tous les jeux')
-- on conflict (niveau) do update set url = excluded.url, libelle = excluded.libelle;

-- 5. Recharge le cache de schéma de l'API ------------------------------
notify pgrst, 'reload schema';
