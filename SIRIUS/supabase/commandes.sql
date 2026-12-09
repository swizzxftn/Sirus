-- ============================================================================
--  SIRUS — États de commande
--  À exécuter UNE FOIS dans Supabase → SQL Editor → Run.
--  Les commandes numérotées (SIR-XXXXXX) ouvertes depuis les formules du site
--  passent par 'attente' puis 'en_cours' ; la contrainte d'origine ne les
--  connaissait pas et refusait l'écriture.
-- ============================================================================

alter table public.commandes drop constraint if exists commandes_etat_check;

alter table public.commandes add constraint commandes_etat_check
  check (etat in ('attente','en_cours','a_verifier','paye','valide','refuse'));

notify pgrst, 'reload schema';
