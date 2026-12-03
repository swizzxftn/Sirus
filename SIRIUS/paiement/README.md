# Paiement des abonnements SIRIUS — SumUp

Ce petit service se déploie sur **Vercel** (ou tout hébergeur Node 18+). Il fait
deux choses, et rien d'autre :

| Route | Rôle |
|---|---|
| `POST /api/checkout` | Appelée par l'application SIRIUS avec la session du client. Crée un **checkout SumUp** au bon montant, rattaché au compte, et renvoie l'URL de paiement à ouvrir. |
| `POST /api/sumup-webhook` | Reçue de SumUp quand un checkout change d'état. Vérifie l'événement, **relit le checkout chez SumUp**, et active l'abonnement dans Supabase uniquement si le statut est `PAID`. |

Aucune clé sensible n'est présente dans l'application : la clé API SumUp et le
`service_role` Supabase restent dans les variables d'environnement Vercel.

## 1. Créer les moyens de paiement chez SumUp

1. Compte SumUp → **Developer settings** → créez une **clé API** (`SUMUP_API_KEY`).
2. Toujours dans Developer settings, créez un **webhook** :
   - URL : `https://<votre-projet>.vercel.app/api/sumup-webhook`
   - événement : changement de statut de checkout (`CHECKOUT_STATUS_CHANGED`)
   - copiez le **secret de signature** (`SUMUP_WEBHOOK_SECRET`).
3. Fixez vos prix : `PRIX_NIVEAU_1`, `PRIX_NIVEAU_2`, `PRIX_NIVEAU_3` en euros.
   Un niveau sans prix renvoie « paiement indisponible » plutôt qu'un montant à 0.

> Les **liens de paiement statiques** SumUp restent utilisables en secours : si
> `/api/checkout` n'est pas déployé, l'application ouvre le lien du niveau stocké
> dans la table `public.liens_paiement`. Dans ce cas l'activation est manuelle
> (ou faite par votre propre webhook), car le lien statique ne porte pas
> l'identité du compte.

## 2. Déployer

```bash
cd SIRIUS/paiement
vercel deploy --prod
```

Puis, dans **Vercel → Settings → Environment Variables**, renseignez les valeurs
de `.env.example` (copiez-le en `.env.local` pour tester en local avec `vercel dev`).

Enfin, remplacez la constante `SiriusCloud.CheckoutUrl`
(`SIRIUS/src/Sirius.Core/Models/AppSettings.cs`) par l'adresse réelle de votre
projet, puis reconstruisez `Sirius.exe`. C'est la seule ligne à changer : le
client n'expose aucun réglage serveur.

## 3. Ce que fait l'activation

À chaque paiement confirmé :

- `public.abonnements` reçoit `statut = 'actif'`, le `niveau` acheté, et une date
  de fin à **+30 jours** (paramétrable via `JOURS_ABONNEMENT`) ;
- si l'abonnement était encore actif, les 30 jours **s'ajoutent** à la date
  existante au lieu de la remplacer ;
- le checkout est inscrit dans `public.paiements` : un webhook rejoué par SumUp
  ne crédite donc jamais deux fois.

L'application constate l'activation via « Vérifier l'abonnement » (Paramètres),
ou automatiquement au bout des 12 h de cache.

## 4. Vérifier avant la mise en service

1. `vercel dev`, puis un `POST /api/checkout` avec un jeton Supabase valide :
   la réponse doit contenir une URL `https://checkout.sumup.com/…`.
2. Payez 1 € en test, puis rejouez la notification SumUp sur
   `/api/sumup-webhook` : la ligne `abonnements` doit passer à `actif`.
3. Rejouez la **même** notification : la réponse doit être `{"already":true}`.

## Aucune sécurité inventée

- SumUp n'envoie pas d'événement signé pour tous ses produits : quand
  `SUMUP_WEBHOOK_SECRET` est vide, le service accepte la notification mais ne
  s'y fie jamais — il **relit le checkout** et n'active que sur `PAID`.
- La signature, quand elle est fournie, est vérifiée en HMAC-SHA256 sur le corps
  brut, en comparaison à temps constant.
- Un montant, une devise et un niveau ne viennent jamais du client : le prix est
  décidé côté serveur, la référence du checkout est construite côté serveur.
