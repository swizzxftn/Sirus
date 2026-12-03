# Site SIRIUS + paiement SumUp

Le site public de l'application, et le service qui encaisse les abonnements. Les
deux vivent dans le **même projet Vercel** : la page appelle `/api/checkout`, donc
aucune URL à configurer entre les deux.

| Fichier | Rôle |
|---|---|
| `index.html` | Accueil : présentation, gros bouton de téléchargement, les trois niveaux. |
| `telechargements.html` | Téléchargement de `Sirius.exe` (et du ZIP), empreintes, étapes d'installation. |
| `abonnement.html` | Les trois niveaux, prix, souscription en ligne. |
| `compte.html` | Espace compte : connexion, inscription, niveau, expiration, renouvellement. |
| `api/checkout.js` | Crée un checkout SumUp au bon montant, rattaché au compte connecté. |
| `api/sumup-webhook.js` | Reçoit SumUp, relit le checkout, active l'abonnement dans Supabase. |
| `assets/` | Styles, scripts, polices et visuels du site. |

## Déployer

```bash
cd SIRIUS/site
vercel deploy --prod
```

Variables d'environnement (Vercel → Settings → Environment Variables), voir
`.env.example` : `SUPABASE_URL`, `SUPABASE_ANON_KEY`, `SUPABASE_SERVICE_ROLE`,
`SUMUP_API_KEY`, `SUMUP_WEBHOOK_SECRET`, `PRIX_NIVEAU_1/2/3`, `JOURS_ABONNEMENT`,
`PAGE_RETOUR`.

`PAGE_RETOUR` doit pointer sur votre site, par exemple
`https://<votre-projet>.vercel.app/compte.html?paiement=merci`.

Puis remplacez la constante `SiriusCloud.CheckoutUrl`
(`SIRIUS/src/Sirius.Core/Models/AppSettings.cs`) par
`https://<votre-projet>.vercel.app/api/checkout`, et reconstruisez `Sirius.exe` :
c'est le seul réglage à faire côté application.

## SumUp, côté prestataire

1. **Developer settings** → créez une **clé API** (`SUMUP_API_KEY`).
2. Créez un **webhook** vers `https://<votre-projet>.vercel.app/api/sumup-webhook`,
   événement `CHECKOUT_STATUS_CHANGED`, et copiez son **secret** (`SUMUP_WEBHOOK_SECRET`).
3. Fixez vos prix dans `PRIX_NIVEAU_1`, `PRIX_NIVEAU_2`, `PRIX_NIVEAU_3` (euros).
4. Mettez les mêmes montants dans `assets/config.js` (`prix`) pour l'affichage.

Les **Payment Links** statiques SumUp restent un secours : si `/api/checkout` n'est
pas déployé, l'application ouvre le lien du niveau stocké dans `public.liens_paiement`.
Un lien statique ne porte pas l'identité du compte, donc l'activation y reste manuelle.

## Ce que fait l'activation

- `public.abonnements` : `statut = 'actif'`, `niveau` acheté, `fin` à **+30 jours**
  (`JOURS_ABONNEMENT`). Un renouvellement **ajoute** les jours à la date existante.
- `public.paiements` : une ligne par checkout payé, ce qui rend un webhook rejoué
  inoffensif.

## Aucune sécurité inventée

- Le prix, la devise et le niveau sont décidés **côté serveur** ; le navigateur ne
  fournit qu'un numéro de niveau et son jeton de session.
- SumUp ne signe pas tous ses événements : sans `SUMUP_WEBHOOK_SECRET`, le service
  accepte la notification mais **relit toujours le checkout** et n'active que sur `PAID`.
- Quand la signature est fournie, elle est vérifiée en HMAC-SHA256 sur le corps brut,
  en comparaison à temps constant.

## Vérifier avant la mise en service

1. `vercel dev`, puis ouvrir `index.html` : les liens de téléchargement pointent vers
   la release GitHub.
2. Se créer un compte depuis `compte.html`, puis souscrire : l'URL SumUp doit s'ouvrir.
3. Payer en test, rejouer la notification sur `/api/sumup-webhook` : la ligne
   `abonnements` passe à `actif` ; la rejouer une seconde fois renvoie `{"already":true}`.
