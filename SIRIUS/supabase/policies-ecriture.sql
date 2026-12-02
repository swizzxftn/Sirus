-- =====================================================================
--  SIRIUS — autoriser la publication depuis SIRIUS Admin
--
--  ⚠  À n'exécuter que si vous acceptez que toute personne possédant la
--  clé anon (elle est publique : elle voyage dans l'exécutable) puisse
--  écrire dans le catalogue. Sur un projet privé, préférez une clé
--  « service_role » saisie uniquement dans l'atelier : ce fichier devient
--  alors inutile.
-- =====================================================================

-- Écriture des fiches ------------------------------------------------
drop policy if exists "catalogue ecriture anon" on public.catalogue;
create policy "catalogue ecriture anon"
  on public.catalogue for all
  to anon
  using (true)
  with check (true);

-- Envoi de fichiers dans le bucket -----------------------------------
drop policy if exists "sirius ecriture anon" on storage.objects;
create policy "sirius ecriture anon"
  on storage.objects for all
  to anon
  using (bucket_id = 'sirius')
  with check (bucket_id = 'sirius');
