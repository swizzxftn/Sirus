# SIRIUS Admin — administration en ligne

Console web qui gère le catalogue du client SIRIUS. Elle ne s'installe pas sur un
poste : elle tourne sur un serveur (Vercel) et parle directement à Supabase.
Publier une fiche, téléverser un `.torrent` ou supprimer une entrée se répercute
immédiatement dans l'application Windows, sans recompiler quoi que ce soit.

## Ce qu'elle fait

- **Connexion** avec un compte Supabase Auth (e-mail + mot de passe).
- **Contrôle d'accès** : seuls les comptes présents dans la table `public.admins`
  peuvent écrire. Un compte ordinaire peut se connecter mais reste bloqué.
- **Liste des fiches** publiées (visuel, titre, catégorie, niveau, à la une).
- **Création / modification** : titre, catégorie, description, niveau requis,
  position d'affichage, « à la une ».
- **Téléversement** du `.torrent`, du visuel et, si besoin, du fichier direct ;
  les fichiers partent dans le bucket public `sirius` et les URLs sont écrites
  dans la fiche.
- **Suppression** : la ligne `catalogue` est retirée et les fichiers du contenu
  sont purgés du bucket. Le client ne voit plus la fiche.

## Mise en route (une seule fois)

1. Exécuter `SIRIUS/supabase/installation.sql` dans l'éditeur SQL Supabase.
   La section 6 crée `public.admins` et réserve l'écriture du catalogue et du
   bucket aux administrateurs.
2. Créer le compte administrateur dans Supabase → *Authentication* → *Users*
   (décocher *Confirm email* pour aller plus vite).
3. Autoriser ce compte :

   ```sql
   insert into public.admins (user_id)
   select id from auth.users where lower(email) = lower('vous@exemple.fr')
   on conflict (user_id) do nothing;
   ```

4. Vérifier les coordonnées du projet dans `assets/config.js` (URL Supabase,
   clé `anon`, bucket `sirius`, table `catalogue`). La clé `anon` est publique :
   elle ne donne aucun droit d'écriture sans un compte administrateur connecté.

## Déploiement sur Vercel

Le dossier est un site statique : aucun build n'est nécessaire.

Option A — depuis le tableau de bord : *Add New… → Project*, choisir le dépôt
GitHub, **Root Directory** = `SIRIUS/admin-web`, Framework Preset = *Other*,
Build Command et Output Directory vides.

Option B — en ligne de commande :

```bash
cd SIRIUS/admin-web
npx vercel deploy --prod
```

Chaque `git push` sur la branche connectée redéploie automatiquement.

## Sécurité

- La clé utilisée est la clé **anon** publique ; aucune clé `service_role`
  n'est présente dans le navigateur.
- Les policies RLS de `installation.sql` n'autorisent l'écriture du catalogue et
  du bucket qu'aux lignes de `public.admins`.
- L'en-tête `Content-Security-Policy` de `vercel.json` limite les appels au
  domaine du projet et à Supabase.

## Fichiers

| Fichier | Rôle |
| --- | --- |
| `index.html` | structure : connexion, liste, éditeur |
| `assets/styles.css` | habillage (même palette que l'application) |
| `assets/config.js` | URL Supabase, clé anon, bucket, table |
| `assets/supabase.js` | session, REST, Storage |
| `assets/admin.js` | logique des écrans |
| `vercel.json` | réglages d'hébergement et en-têtes |
