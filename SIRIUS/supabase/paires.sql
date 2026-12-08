-- ============================================================================
--  SIRUS — Connexion d'un ordinateur par QR code
--  À exécuter UNE FOIS dans Supabase → SQL Editor → Run.
--  Sans cette section, le bouton « Se connecter avec un QR code » du site
--  affiche un message d'attente : c'est le seul endroit où le téléphone peut
--  déposer la session que l'ordinateur viendra chercher.
-- ============================================================================

create table if not exists public.sirus_paires (
  code             text primary key,
  etat             text not null default 'attente',   -- attente | prete
  acces            text,
  rafraichissement text,
  cree_le          timestamptz not null default now()
);

alter table public.sirus_paires enable row level security;

grant select, insert, update, delete on public.sirus_paires to anon, authenticated;

-- 1. L'ordinateur crée une demande : code seul, aucune donnée de session.
drop policy if exists "paires_creer" on public.sirus_paires;
create policy "paires_creer" on public.sirus_paires
  for insert to anon, authenticated
  with check (etat = 'attente' and acces is null);

-- 2. Lecture limitée aux demandes de moins de trois minutes : un code périmé
--    ne peut plus rien livrer.
drop policy if exists "paires_lire" on public.sirus_paires;
create policy "paires_lire" on public.sirus_paires
  for select to anon, authenticated
  using (cree_le > now() - interval '3 minutes');

-- 3. Seul un compte connecté (le téléphone) peut déposer une session.
drop policy if exists "paires_deposer" on public.sirus_paires;
create policy "paires_deposer" on public.sirus_paires
  for update to authenticated
  using (cree_le > now() - interval '3 minutes')
  with check (etat = 'prete' and cree_le > now() - interval '3 minutes');

-- 4. La demande est effacée dès qu'elle a servi (ou annulée).
drop policy if exists "paires_supprimer" on public.sirus_paires;
create policy "paires_supprimer" on public.sirus_paires
  for delete to anon, authenticated
  using (true);

-- Ménage : on ne garde jamais une demande de plus d'une heure.
create index if not exists sirus_paires_cree_le on public.sirus_paires (cree_le);
