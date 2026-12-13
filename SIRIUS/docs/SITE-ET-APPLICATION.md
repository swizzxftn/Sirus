> Application pour téléphone : voir `APPLICATION-MOBILE.md`.

> Mise à jour automatique du launcher : voir `MISE-A-JOUR.md`.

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

La clé est en place : le site utilise les vrais comptes Supabase. Si le service
est injoignable (bloqueur de pub, réseau coupé), la page continue de s'afficher
et les comptes restent alors enregistrés sur l'appareil, sans message d'erreur.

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
release GitHub** du dépôt `swizzxftn/Sirus` (`releases/latest`), ce qui suit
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

**Tarifs** : Basic 1 €/mois · Plus 3 €/mois · Max 5 €/mois (modifiables dans
le panneau Admin du site). Le launcher, lui, reste gratuit à télécharger.

Le parcours : **Choisir Basic / Plus / Max** → récapitulatif de commande (plan,
compte, renouvellement, TVA 20 %, total) → paiement → confirmation.

### Trois façons d'encaisser, dans cet ordre de priorité

| Priorité | Ce qu'il faut | Ce qui s'affiche | Encaissement |
| --- | --- | --- | --- |
| 1 | `CONFIG.payment.links` rempli (3 liens SumUp) | La page SumUp est **intégrée dans la page de commande** (cadre) | **Réel**, sans serveur |
| 2 | `SUMUP_API_KEY` + `SUMUP_MERCHANT_CODE` sur Vercel | Les champs carte du **module SumUp**, dans notre page | **Réel**, automatique |
| 3 | Rien | « Encaissement pas encore activé », montant rappelé, aucun prélèvement | Aucun |

### Option 1 — sans serveur, dans le HTML seul

1. SumUp → *Payment links* → créer trois liens : 1 €, 3 €, 5 €.
2. Les coller dans le fichier, tout en bas de `CONFIG` :

```js
payment: {
  links: {
    basic: 'https://pay.sumup.com/b2c/XXXXXXXX',
    plus:  'https://pay.sumup.com/b2c/YYYYYYYY',
    max:   'https://pay.sumup.com/b2c/ZZZZZZZZ'
  }
}
```

Le client saisit sa carte dans le cadre SumUp affiché **dans la page**. Vous
activez ensuite l'abonnement depuis l'admin (ou par SQL).

### Option 2 — automatique (recommandé)

Créer une clé API SumUp (*Settings → API keys*) et relever le code marchand,
puis Vercel → Settings → Environment Variables :

| Variable | Valeur |
| --- | --- |
| `SUMUP_API_KEY` | `sup_sk_…` |
| `SUMUP_MERCHANT_CODE` | `MH…` (8 caractères) |
| `SITE_URL` | l'adresse publique du site |
| `SUPABASE_URL` | `https://bihdcohcjnzdtfeisfwj.supabase.co` |
| `SUPABASE_ANON_KEY` | la clé publique `anon` |
| `SUPABASE_SERVICE_KEY` | la clé `service_role` — **jamais dans une page** |

`api/sumup.js` fait tout : création du paiement (prix fixé côté serveur),
vérification auprès de SumUp, puis activation de l'abonnement par la fonction
SQL `sirius_activer_abonnement()`. Après un paiement `PAID`, l'accès s'ouvre
seul pour 31 jours.

> **Pourquoi une clé ne peut pas être dans le HTML.** Une clé SumUp permet
> d'encaisser *et* de rembourser : publiée dans une page, elle est lisible par
> n'importe qui. C'est la seule raison pour laquelle il reste un fichier côté
> serveur. Le site, lui, tient bien dans un seul HTML.

> **Conformité.** Les numéros de carte ne doivent pas transiter par un
> serveur que vous exploitez sans certification PCI-DSS. Dans les deux
> options ci-dessus, la carte est saisie chez SumUp.

### Aucun paiement sur le site

Le site ne propose plus de règlement par carte : le paiement se fait sur le
serveur Discord, et le client reçoit un code d'activation qu'il saisit dans son
compte. Le code SumUp côté navigateur (`api/sumup.js`) reste en place mais n'est
plus atteignable depuis l'interface.

### Codes d'activation

L'administrateur crée un code dans l'admin (onglet **Codes**) : formule, durée,
nombre d'utilisations. `public.sirius_creer_code()` fabrique un code
`SIRUS-XXXX-XXXX` (sans caractères ambigus) et l'enregistre dans
`public.codes_acces`.

Le client le saisit dans **son compte** sur le site : `public.sirius_utiliser_code()`
vérifie que le code existe, est actif, non expiré et non épuisé, incrémente
l'usage, puis ouvre l'abonnement (niveau selon la formule, fin = date actuelle
ou fin en cours + durée). Le launcher récupère ensuite l'accès à sa prochaine
relecture.

Les codes sont invisibles pour les visiteurs : seule la fonction
`security definer` peut les consommer, la table est réservée à l'administrateur.

### Modification d'un abonnement par l'admin

Le site passe par la fonction SQL `public.sirius_admin_definir_plan(p_user, p_plan, p_statut, p_fin)`
(section 9.14) : elle vérifie elle-même `sirius_est_admin()`, écrit dans
`public.abonnements` avec des dates ISO et renvoie la ligne finale. Si la
fonction n'existe pas encore (script SQL non relancé), le site retombe sur
l'écriture dans la vue `subscriptions`.

Les refus ne sont plus silencieux : erreur PostgREST, zéro ligne modifiée et
fonction absente sont distingués, et le message s'affiche en notification.

### Confirmation du paiement

Deux niveaux :

| Situation | Confirmation |
| --- | --- |
| Module SumUp (clés serveur) | Vérification automatique auprès de SumUp : le reçu affiche « Paiement confirmé par SumUp » |
| Lien de paiement (sans serveur) | Le client colle le code de transaction de son reçu ; la commande part en « En attente de vérification » dans l'admin |

Le reçu contient le numéro de commande, la date, le compte, la formule, la TVA,
le code de transaction et le total. Il est imprimable (`window.print()` avec
feuille de style dédiée) donc enregistrable en PDF.

L'onglet **Commandes** de l'admin liste les déclarations : `Valider` active la
formule et marque la commande, `Refuser` la clôture. Table support :
`public.commandes` (section 9.3 de `installation.sql`).

### Tester sans argent

Le site ne propose plus de faux formulaire : sans configuration SumUp, la page
de commande affiche un message explicite et ne prétend jamais encaisser. Pour
un test de bout en bout sans argent, utilisez les liens de paiement SumUp en
mode test du tableau de bord.

## 9. Ce qui reste à faire de votre côté

- `adminEmail` dans `CONFIG` : c'est l'adresse qui reçoit le rôle administrateur
  par défaut côté affichage ; le rôle réel vient de la table `profils`, donc
  appliquez la section 2.
- Les liens de paiement SumUp : `public.liens_paiement` (section 4 du script) —
  ce sont les mêmes que ceux utilisés par l'application.

## Commander une formule : numéro et ticket #key

« Commander Basic / Plus / Max sur Discord » ne renvoie plus directement vers
Discord : le site **crée une commande** et affiche son numéro (`SIR-XXXXXX`)
avec un bouton de copie.

1. Le client copie le numéro.
2. Il ouvre un ticket dans le salon **#key** et colle le numéro.
3. L'administrateur retrouve la commande dans *Administration → Commandes*
   (recherche par numéro, e-mail ou formule), l'ouvre en **fiche détaillée**
   — date, compte, formule, montant, TVA, état — et fait avancer son état :
   *En cours*, *Valider et activer*, *Remettre en attente*, *Refuser*.

Le client suit l'état dans *Mon compte → Mes commandes*.

États : `attente`, `en_cours`, `a_verifier`, `paye`, `valide`, `refuse`.

### SQL

La contrainte d'origine de `public.commandes` n'autorisait que
`a_verifier, paye, valide, refuse`. Exécuter **la section 15** de
`supabase/installation.sql` (ou `supabase/commandes.sql`) ajoute
`attente` et `en_cours`.

## Compte à rebours d'une sortie

Un jeu peut être annoncé avant sa sortie. La fiche porte alors deux champs :

| Champ | Colonne `catalogue` | Effet |
|---|---|---|
| Compte à rebours | `compte_a_rebours` (booléen) | remplace le bouton Installer par un compte à rebours |
| Date de sortie | `sortie_le` (date) | fin du compte à rebours, fixée à 23:59 ce jour-là |

Ils se règlent dans **`SIRIUSAdmin`** (case « Compte à rebours » + date
`AAAA-MM-JJ`), et se publient avec le reste de la fiche. La migration s'exécute
avec `supabase/compte-a-rebours.sql` (ou la section correspondante de
`installation.sql`).

Ce que cela produit :

- **launcher** : la fiche quitte « Popular Games » et « All games » et occupe une
  grande carte centrée, avec les jours, heures, minutes et secondes qui
  descendent chaque seconde ; le bouton d'installation est absent, la fiche
  détaillée affiche « SORTIE DANS *n* JOURS » et reste verrouillée ;
- **site** : la page **À venir** montre la même carte, centrée, avec l'affiche du
  jeu et le compte à rebours ; un clic ouvre l'annonce, dans la même animation
  que les captures. Le site lit la date publiée, et l'administrateur peut aussi
  la régler directement dans *Admin → Réglages* (activation, date, titre).

Règles tenues par le code :

- sans interrupteur, ou sans date lisible, **aucun** compte à rebours : la fiche
  reste installable et le site l'ignore ;
- passé la date, la fiche redevient normale d'elle-même (bouton Installer) ;
- une fiche à venir n'est jamais installable, même avec l'abonnement le plus
  haut.

## Téléchargement : deux chemins, un seul bouton

Le dépôt de l'application est **public**. La CI dépose à chaque compilation
`Sirius.exe`, `SiriusAdmin.exe`, l'archive et `SHA256SUMS.txt` dans une release
roulante, `derniere-compilation`. Elle est marquée « pré-version » : elle ne prend
jamais la place des versions publiées à la main. L'adresse est stable et ne
change jamais :

```
https://github.com/swizzxftn/Sirus/releases/download/derniere-compilation/Sirius.exe
```

Le bucket **public** `mises-a-jour` du projet Supabase sert de second chemin (le
même fichier que celui du canal de mise à jour du launcher) :

```
https://bihdcohcjnzdtfeisfwj.supabase.co/storage/v1/object/public/mises-a-jour/Sirius.exe
```

Le bouton de téléchargement interroge les trois adresses dans cet ordre —
compilation roulante, dernière version publiée à la main
(`releases/latest/download/Sirius.exe`), bucket — et ouvre la première qui
répond. Si les trois manquent (404), il le dit et propose le Discord au lieu
d'ouvrir une page d'erreur.

Ce que cela impose :

- la release roulante doit exister : le premier build après le passage en public
  la crée ;
- les secrets `SUPABASE_URL` et `SUPABASE_SERVICE_KEY` ne sont utiles que pour le
  second chemin et pour la mise à jour automatique : sans eux la release suffit ;
- une adresse enregistrée autrefois dans les réglages (ancien bucket, ancienne
  release) revient automatiquement au lien officiel ; une adresse choisie par
  l'administrateur est conservée.
