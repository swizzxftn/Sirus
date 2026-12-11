# Deux dépôts : ce qui va où

Le projet est réparti en deux dépôts GitHub pour que l'application soit publique

- **`swizzxftn/SiriuS`** — public : le launcher, l'application d'administration,
  la documentation et les captures. La CI y compile `Sirius.exe` et le publie
  dans la release `sirius-v1.0.0`, que le site télécharge.
- **`swizzxftn/SiriuS-prive`** — privé : le site (`site/`), le SQL Supabase
  (`supabase/`) et les tests (`tests/`).

## Pourquoi cette séparation

Le site contient les identifiants publics du projet, les liens de paiement et
les adresses du Discord ; le SQL décrit les tables, les RPC et les politiques
d'accès. Rien de tout cela n'a besoin d'être lisible par n'importe qui, alors que
le code du launcher gagne à être public (téléchargement sans compte, suivi des
versions, transparence).

## Ce qui n'est plus suivi dans le dépôt public

```
/SIRIUS/site/
/SIRIUS/supabase/
```

Ces deux dossiers sont listés dans le `.gitignore` de la racine : ils restent
sur le disque de la personne qui développe, mais `git` les ignore. Les retirer du
suivi ne supprime aucun fichier :

```bash
git rm -r --cached SIRIUS/site SIRIUS/supabase   # index seulement
```

## Mettre à jour le dépôt privé

Depuis un clone qui contient encore les fichiers :

```bash
git clone https://github.com/swizzxftn/SiriuS-prive.git
cp -r SIRIUS/site SIRIUS/supabase SIRIUS/tests SiriuS-prive/SIRIUS/
cd SiriuS-prive && git add -A && git commit -m "Site et SQL" && git push
```

Le site publié sur Vercel se reconnecte ensuite à `SiriuS-prive` (dossier racine
`SIRIUS/site`, fonction `api/sumup.js` comprise).

## Historique

Les fichiers retirés du suivi restent présents dans les commits antérieurs du
dépôt devenu public. Si le contenu ne doit plus y figurer, il faut réécrire
l'historique (`git filter-repo`) ou repartir d'un dépôt neuf ; cette opération
est destructive et se décide avant le passage en public.
