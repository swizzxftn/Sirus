# Ajouter et supprimer des jeux, pour de vrai

Le client `Sirius.exe` ne contient **aucun jeu en dur** : il affiche exactement
la table `public.catalogue` du projet Supabase. Pour changer le catalogue, on
passe donc par `SiriusAdmin.exe` (l'atelier), jamais par le client.

## 0. Le SQL à exécuter (une seule fois)

Supabase → **SQL Editor** → *New query* → coller le contenu de
[`supabase/catalogue-seul.sql`](../supabase/catalogue-seul.sql) → **Run**.
Ce script crée la table `public.catalogue`, le bucket public `sirius`, la
lecture publique du catalogue et du bucket. Il est idempotent : le relancer ne
casse rien. Pour installer aussi les comptes, abonnements et liens de paiement,
utilisez `supabase/installation.sql`.

## 1. Brancher l'atelier (une seule fois)

1. Ouvrir le projet Supabase → **Project Settings → API**.
2. Copier la clé **`service_role`** (la longue, jamais la `anon`).
3. Dans `SiriusAdmin.exe` : coller l'URL du projet (`https://<ref>.supabase.co`)
   et cette clé, puis **Charger le catalogue en ligne**.
4. Cliquer **Tester la connexion**. Le rapport doit afficher quatre lignes `OK` :

```
OK   · projet https://<ref>.supabase.co
OK   · table « catalogue » lisible (0-0/12)
OK   · bucket « sirius » présent
OK   · écriture dans le bucket autorisée
OK   · fichier témoin supprimé
OK   · droit de suppression sur le catalogue confirmé
```

Si une ligne est en `ÉCHEC`, la cause est écrite à côté :

| Message | Cause | Correction |
| --- | --- | --- |
| `401` / `row-level security` | clé `anon` collée au lieu de `service_role` | recopier la clé service_role |
| `404` sur la table | script SQL jamais exécuté | exécuter [`supabase/catalogue-seul.sql`](../supabase/catalogue-seul.sql) (ou `installation.sql` pour tout) |
| `bucket « sirius » absent` | script partiel | ré-exécuter `installation.sql` (section stockage) |
| `écriture refusée` | bucket privé / politiques absentes | ré-exécuter la section stockage du script |

Le diagnostic ne modifie rien : il lit la table, dépose puis **supprime** un
fichier témoin, et envoie une suppression sur un identifiant inexistant
(`_diagnostic_`) qui n'efface aucune ligne.

## 2. Ajouter un jeu

1. **Nouvelle fiche** → saisir le titre (obligatoire), la catégorie, la
   description.
2. **Choisir…** à côté de *Source* : un `.torrent`, ou un fichier direct
   (`.zip`, `.exe`, `.7z`…) si le jeu est hébergé ailleurs.
3. **Choisir…** à côté de *Jaquette* : `jpg`, `jpeg` ou `png`. Sans jaquette, le
   client affiche l'initiale du titre sur un fond graphite.
4. Choisir le niveau (1 à 3), cocher *Afficher dans « À la une »* si le jeu doit
   occuper la bannière de l'accueil.
5. **Publier sur Supabase**.

À la publication, chaque fichier est envoyé dans le bucket `sirius`, sous
`<id-de-la-fiche>/cover.jpg`, `source.torrent` ou `fichier.zip`, et la ligne du
catalogue ne contient que des **URL publiques** : aucun chemin `C:\Users\…`
n'est publié.

## 3. Modifier un jeu

Sélectionner la fiche dans la liste, changer ce qui doit l'être, **Publier**.
La mise à jour réécrit la ligne existante (`id` conservé) et ne remplace que les
fichiers que vous avez choisis à nouveau.

## 4. Supprimer un jeu

1. Sélectionner la fiche.
2. **Supprimer** → confirmer.

L'atelier supprime la ligne du catalogue **et** le dossier `<id>/` du bucket.
Le jeu disparaît du client ; les copies déjà téléchargées sur un poste ne sont
pas touchées (la fiche n'existe plus, donc elles ne sont plus proposées).

## 5. Quand le client voit-il le changement ?

| Moment | Relecture du catalogue |
| --- | --- |
| Démarrage de `Sirius.exe` | oui |
| Toutes les 60 secondes | oui, en arrière-plan |
| Retour sur la fenêtre (alt-tab) | oui, au plus une fois toutes les 20 s |
| Bouton ↻ de la page **Bibliothèque** | immédiat |

Une fiche ajoutée apparaît donc dans les secondes qui suivent sa publication,
sans redémarrer le client. Une fiche supprimée disparaît de la même façon.

## 6. Ce qui n'est pas géré (à savoir)

- **Pas de téléversement en masse** : une fiche à la fois.
- **Pas de « brouillon »** : tout ce qui est dans l'atelier et publié est visible
  par les clients connectés.
- Le client garde le dernier catalogue reçu en mémoire : si Supabase ne répond
  pas, il affiche l'état précédent plutôt qu'une page vide, et le signale dans
  les notifications.
