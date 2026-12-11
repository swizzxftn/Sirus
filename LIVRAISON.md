# LIVRAISON — à télécharger / à exécuter

Tout ce qui a été fait est réparti sur deux dépôts :

- **`swizzxftn/SiriuS`** (public) : l'application, l'administration, la
  documentation, et la release qui sert `Sirius.exe` ;
- **`swizzxftn/SiriuS-prive`** (privé) : le site, le SQL et les tests — les liens
  ci-dessous demandent donc une connexion GitHub.

Voici les quatre fichiers qui comptent, les liens directs, et les gestes à faire
de votre côté.

## 1. Les fichiers à récupérer

| Fichier | Lien direct (clic droit → « Enregistrer ») | Rôle |
| --- | --- | --- |
| `index.html` | `https://github.com/swizzxftn/SiriuS-prive/raw/main/SIRIUS/site/index.html` | **Le site complet, en un seul fichier** : 436 Ko, les 4 captures du launcher sont dedans (base64). Double-clic → il s'ouvre. Aucun autre fichier nécessaire. |
| `installation.sql` | `https://github.com/swizzxftn/SiriuS-prive/raw/main/SIRIUS/supabase/installation.sql` | Tout le backend Supabase : tables, sécurité, profils, abonnements, catalogue, paiement. |
| `sumup.js` | `https://github.com/swizzxftn/SiriuS-prive/raw/main/SIRIUS/site/api/sumup.js` | Paiement SumUp : création, vérification, activation de l'abonnement. Un seul fichier. |
| `SITE-ET-APPLICATION.md` | `https://github.com/swizzxftn/SiriuS/blob/main/SIRIUS/docs/SITE-ET-APPLICATION.md` | Le mode d'emploi détaillé. |

## 2. Le SQL (une seule fois)

Supabase → **SQL Editor** → coller tout `installation.sql` → **Run**.
Le script peut être relancé sans risque.

Ensuite, votre compte administrateur :

```sql
update public.profils set role = 'admin'
 where id = (select id from auth.users where lower(email) = lower('lukapagnoux3@gmail.com'));
```

## 3. La clé publique (pour partager les comptes avec l'application)

Supabase → Settings → API → **anon public** (commence par `eyJ…`).
Elle se colle dans le site, ligne `supabaseAnonKey`, dans `CONFIG`.
Elle est déjà en place. Sans elle, les comptes restent sur l'appareil du visiteur.
C'est la **seule** clé qui a le droit d'être dans une page web.

## 4. Les tarifs

Basic **1 €/mois** · Plus **3 €/mois** · Max **5 €/mois** (modifiables dans
l'admin du site). Le launcher reste gratuit au téléchargement.

## 4 ter. La confirmation de paiement

Chaque commande reçoit un **numéro** (`SIR-XXXXXX`) affiché dans le récapitulatif.

1. Le client paie chez SumUp (lien ou module carte).
2. Il colle le **code de transaction** de son reçu SumUp dans le bloc
   « Confirmer votre paiement ».
3. Un **reçu** s'affiche : numéro, date, compte, formule, TVA, code, montant,
   état « En attente de vérification » (imprimable / enregistrable en PDF).
4. Dans l'admin, onglet **Commandes** : vous comparez le code avec SumUp puis
   **Valider** — l'abonnement s'active immédiatement, ou **Refuser**.

Quand le module SumUp est actif (clés sur Vercel), le paiement est vérifié
automatiquement : le reçu passe directement en « Paiement confirmé par SumUp »
sans intervention.

Nouvelle table nécessaire : `public.commandes` (section 9.3 du SQL).

## 4 quater. Les codes d'activation

Admin → onglet **Codes** → formule + durée + utilisations → **Créer le code**.
Le code s'affiche (`SIRUS-XXXX-XXXX`) avec un bouton **Copier**. Le client le
saisit dans son compte sur le site : l'abonnement s'ouvre immédiatement, sans
paiement. Un code peut être désactivé à tout moment.

Table : `public.codes_acces` (section 12 du SQL).

## 4 bis. Le paiement par carte

Le site affiche : récapitulatif de commande (plan, compte, renouvellement,
TVA 20 %, total) puis le bloc carte.

- **Avec les trois liens collés** (c'est fait) : chaque formule ouvre son
  cadre de paiement SumUp dans la commande, encaissement réel.
- **Sans lien ni clé** : le bloc affiche « Encaissement pas encore activé » et
  rappelle que rien n'a été débité. Aucun faux paiement n'est proposé.
- **Avec les clés** (Vercel → Settings → Environment Variables) :

| Variable | Valeur |
| --- | --- |
| `SUMUP_API_KEY` | clé secrète SumUp |
| `SUMUP_MERCHANT_CODE` | code marchand à 8 caractères |
| `SITE_URL` | l'adresse publique du site |
| `SUPABASE_URL` | `https://bihdcohcjnzdtfeisfwj.supabase.co` |
| `SUPABASE_ANON_KEY` | la clé publique `anon` |
| `SUPABASE_SERVICE_KEY` | la clé `service_role` — **uniquement ici** |

Le module SumUp remplace alors les champs : les numéros de carte sont saisis
dans son cadre sécurisé, jamais chez nous (c'est ce qui évite une
certification PCI-DSS lourde). Voir la section 8 de `SITE-ET-APPLICATION.md`.

## 5. Publier sur Vercel (30 secondes, à la main)

Le déploiement automatique est bloqué côté Vercel : leur service répond
« GitHub API rate limit exceeded » (429) à chaque tentative, depuis
plusieurs heures. Ce n'est pas une erreur du site.

1. Vercel → **Add New… → Project** → importer `swizzxftn/SiriuS-prive`
   (le site n'est plus dans le dépôt public).
2. **Root Directory** : `SIRIUS/site`.
3. Framework : *Other* — aucune commande de build, aucun dossier de sortie.
4. **Deploy**.

Le projet `sirius-admin` est déjà réglé sur `SIRIUS/site` ; il suffit de
l'importer. Ensuite chaque `git push` sur `main` du dépôt privé redéploie tout
seul. La répartition des deux dépôts est décrite dans `SIRIUS/docs/DEPOTS.md`.

## 6. Où en sont les comptes

| Élément | État |
| --- | --- |
| Inscription / connexion | Fait. Sans clé `anon` : local ; avec la clé : les mêmes comptes que l'application. |
| Rôle administrateur | Fait. Le rôle est lu dans `profils`, jamais dans la page. |
| Un client peut-il se donner un Max ? | Non. Le statut ne peut passer à `actif` que par un paiement vérifié ou par vous (RLS + fonction révoquée). |
| Panneau admin | Fait : plan, activer/couper, prolonger 30 jours, rôle, supprimer, réglages (Discord, lien de téléchargement, visuel, prix). |
| Abonnement partagé avec l'application | Prévu par le SQL (`abonnements.niveau` 1/2/3, `statut`, `fin`). Non testé sur votre vrai Supabase : il me manque la clé `anon`. |
| Paiement réel | Branché, mais pas testé avec un vrai compte SumUp (aucune clé fournie). |

## 7. Ce qui a été vérifié ici

Chromium, sur le fichier livré : les 4 captures s'affichent en base64, la
galerie s'ouvre en grand, la connexion fonctionne, le récapitulatif affiche le
bon total, le parcours commande va jusqu'au bloc de paiement, et aucune erreur
JS n'apparaît — en local comme servi en HTTP. Le 05/12 : audit du DOM sur le
fichier livré (3 cartes 1/3/5 €, 6 images intégrées, 4 vignettes, 0 erreur JS,
aucun identifiant en clair, aucun libellé « démonstration »).
