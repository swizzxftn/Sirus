# Brancher le site sur la même base que l'application

Le site (`site/index.html`) et l'application (`Sirius.exe`) parlent **au même
projet Supabase**. Un compte créé sur le site se connecte donc dans
l'application avec le même e-mail et le même mot de passe, et un abonnement
validé côté site ouvre les jeux du palier correspondant.

## 1. Le SQL à exécuter

Supabase → **SQL Editor** → *New query* → coller tout
[`supabase/installation.sql`](../supabase/installation.sql) → **Run**.

La section **9. SITE WEB** ajoute ce qui manque au site :

| Le site demande | Ce qui existe maintenant | Nature |
| --- | --- | --- |
| `profiles` | vue sur `public.profils` (id, email, display_name, role, created_at) | vue |
| `subscriptions` | vue sur `public.abonnements` (plan, status, expires_at, updated_at) | vue |

Correspondance automatique :

| Site | Application | Signification |
| --- | --- | --- |
| `plan = 'basic'` | `niveau = 1` | Basic |
| `plan = 'plus'` | `niveau = 2` | Plus |
| `plan = 'max'` | `niveau = 3` | Max |
| `status = 'active'` | `statut = 'actif'` | accès ouvert |
| `status = 'inactive'` | `statut = 'inactif'` | accès fermé |
| `expires_at` | `fin` | date de fin |

Le script est **relançable** : vous pouvez l'exécuter à nouveau sur un projet
qui a déjà servi, rien n'est perdu.

## 2. Donner le rôle administrateur à votre compte

Une fois, dans le SQL Editor (adaptez l'e-mail) :

```sql
update public.profils
   set role = 'admin'
 where id = (select id from auth.users where lower(email) = lower('lukapagnoux3@gmail.com'));
```

Sans cette ligne, la page « Admin » du site s'affiche mais toutes les actions
sont refusées (le rôle `user` n'a aucun droit sur les autres comptes).

## 3. Coller la clé publique dans le site

Supabase → **Project Settings → API** → copier la clé **`anon public`** (elle
commence par `eyJ…`), puis dans `site/index.html` :

```js
const CONFIG = {
  supabaseUrl: 'https://bihdcohcjnzdtfeisfwj.supabase.co',
  supabaseAnonKey: '',   // ← collez ici la clé anon public
  ...
```

Tant que la clé est vide, le site fonctionne en **mode démonstration locale**
(comptes stockés dans le navigateur). Dès qu'elle est renseignée, le site passe
en mode « Supabase » et utilise les vrais comptes.

**Ne mettez jamais la clé `service_role` dans une page web** : elle contourne
toutes les règles de sécurité et serait visible par n'importe quel visiteur.
La clé `anon` est publique par conception, c'est le RLS qui protège les données.

## 4. Ce qui est autorisé, et ce qui ne l'est pas

Le SQL a été exécuté sur un PostgreSQL 16.2 avec des sessions simulées ; voici
ce qui a été constaté, et qui vaut pour le site :

| Action | Résultat |
| --- | --- |
| Un visiteur crée un compte | profil et ligne d'abonnement créés automatiquement |
| Lecture de son profil / de son abonnement | autorisée |
| Lecture du profil d'un autre compte | refusée (une seule ligne visible) |
| Se donner le rôle `admin` | refusé par un déclencheur, même en écrivant directement dans la table |
| Demander le plan Max depuis le site | demande enregistrée, **statut inchangé : inactif** |
| Résilier son abonnement | autorisé (actif → inactif) |
| S'activer soi-même | impossible : seule l'administration ou le paiement valide l'accès |
| L'administrateur active / prolonge / coupe | autorisé (statut, palier et date de fin) |
| L'administrateur change un rôle, supprime un compte | autorisé |
| Un client supprime un compte | refusé |

Autrement dit : le bouton « Choisir ce plan » du site **enregistre une demande**,
il n'ouvre pas l'accès. L'ouverture vient du paiement confirmé (mise à jour par
le webhook SumUp ou par vous, dans le SQL Editor ou la page Admin du site),
puis le client clique « Vérifier l'abonnement » dans l'application.

## 5. Activer un abonnement après un paiement

```sql
update public.abonnements
   set statut = 'actif',
       niveau = 3,                              -- 1 Basic, 2 Plus, 3 Max
       fin    = now() + interval '30 days'
 where lower(email) = lower('client@exemple.fr');
```

Le client ouvre ensuite **Paramètres → Vérifier l'abonnement** : les cartes se
dégrisent, `Installer` et `Jouer` redeviennent actifs.

## 6. Héberger le site

Le fichier est autonome (HTML + CSS + JS, aucune compilation). Sur Vercel :
déposez `SIRIUS/site/` comme racine du projet, framework « Other », aucune
commande de build, et le site est servi tel quel. La clé `anon` reste dans le
fichier (elle est publique).

## 7. Les visuels et le téléchargement du site

Le site ne télécharge plus un fichier local : le bouton ouvre la **dernière
release GitHub** du dépôt `swizzxftn/SiriuS` (`releases/latest`), ce qui suit
automatiquement chaque nouvelle version publiée.

| Bouton | Adresse |
| --- | --- |
| Télécharger pour Windows | `.../releases/latest/download/Sirius-win-x64.zip` |
| Sirius.exe seul | `.../releases/latest/download/Sirius.exe` |
| Sommes SHA-256 | `.../releases/latest/download/SHA256SUMS.txt` |
| Toutes les versions | `.../releases/latest` |

Les visuels du launcher sont dans `SIRIUS/site/assets/` :

- `launcher-accueil.jpg` — visuel du haut de l'accueil ;
- `launcher-bibliotheque.jpg`, `launcher-telechargements.jpg`,
  `launcher-compte.jpg` — galerie « Le launcher, écran par écran ».

Pour les remplacer : déposez une nouvelle image au même nom (JPEG, largeur
idéale 1400 px, moins de 150 Ko) ; rien d'autre à changer. Un administrateur
peut aussi changer l'image de l'accueil depuis le panneau Admin du site
(réglages `heroImage`) sans toucher au code.

Aperçus du site livré : `SIRIUS/docs/apercu/site/`.

## 8. Paiement par carte (SumUp, intégré au site)

Le parcours : **Choisir Plus / Choisir Max** → un récapitulatif de commande
(plan, compte, date de renouvellement, TVA, total) → un bloc « Paiement par
carte » → le paiement, puis la confirmation.

Deux fonctionnements, automatiques :

| Situation | Ce qui s'affiche |
| --- | --- |
| Clés SumUp absentes | Formulaire de démonstration. Le numéro est vérifié sur place (Luhn), jamais transmis. Rien n'est débité. |
| `SUMUP_API_KEY` + `SUMUP_MERCHANT_CODE` présents | Le module **SumUp Card Widget** remplace le formulaire : les champs de carte sont ceux de SumUp, dans un cadre sécurisé. Le numéro ne passe jamais par le site. |

### Pour encaisser réellement

1. Créer un compte SumUp Business, puis demander une **clé API** (SumUp →
   Settings → API keys) et relever le **code marchand** (8 caractères).
2. Vercel → projet `sirius-admin` → Settings → Environment Variables :

| Variable | Valeur |
| --- | --- |
| `SUMUP_API_KEY` | la clé secrète SumUp (`sup_sk_…`) |
| `SUMUP_MERCHANT_CODE` | le code marchand (`MH…`) |
| `SITE_URL` | l'URL publique, ex. `https://sirius-admin.vercel.app` |
| `SUPABASE_URL` | `https://bihdcohcjnzdtfeisfwj.supabase.co` |
| `SUPABASE_ANON_KEY` | la clé publique `anon` (la même que dans le site) |
| `SUPABASE_SERVICE_KEY` | la clé `service_role` — **uniquement ici**, jamais dans une page |

3. Redéployer. Le bouton « Payer » ouvre alors le vrai paiement SumUp.

### Ce qui se passe côté serveur

- `api/checkout.js` crée le paiement avec la clé secrète. **Le prix est fixé
  ici**, côté serveur : impossible de payer 0,01 € un abonnement Max.
- `api/checkout-status.js` redemande l'état à SumUp (le navigateur n'est jamais
  cru sur parole). Si le paiement est `PAID`, il appelle la fonction SQL
  `sirius_activer_abonnement()` avec la clé service : l'abonnement passe à
  `actif`, au bon niveau, pour 31 jours.
- Cette fonction SQL n'est exécutable ni par `anon` ni par `authenticated` :
  un visiteur ne peut pas s'offrir un Max depuis la console du navigateur.

> **Conformité.** Collecter soi-même un numéro de carte oblige à une
> certification PCI-DSS lourde. C'est pour cela que les champs affichés sont
> ceux de SumUp : la carte est saisie dans leur cadre, pas dans une page qui
> enregistrerait les numéros. Ne remplacez jamais ce bloc par des champs
> « maison » envoyés à Supabase.

### Tester sans argent

Utilisez le formulaire de démonstration avec `4242 4242 4242 4242`, `12/30`,
`123` : la validation passe et le plan est enregistré comme demandé.

## 9. Ce qui reste à faire de votre côté

- `adminEmail` dans `CONFIG` : c'est l'adresse qui reçoit le rôle administrateur
  par défaut côté affichage ; le rôle réel vient de la table `profils`, donc
  appliquez la section 2.
- Les liens de paiement SumUp : `public.liens_paiement` (section 4 du script) —
  ce sont les mêmes que ceux utilisés par l'application.
