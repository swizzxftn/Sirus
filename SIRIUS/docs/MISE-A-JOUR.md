# Mise à jour automatique

Le launcher se met à jour comme Discord : il vérifie au démarrage, télécharge
en silence pendant que vous jouez, et remplace son exécutable quand vous le
fermez. La fois suivante, vous ouvrez déjà la nouvelle version.

## Comment ça marche

1. **Vérification** — au lancement, SIRIUS lit la table `public.versions`
   (section 13 du SQL). Il retient la ligne la plus récente et la compare à sa
   propre version compilée.
2. **Téléchargement** — si elle est plus récente, le fichier descend en
   arrière-plan dans `%AppData%\SIRIUS\maj\Sirius.exe`. Un bandeau discret
   affiche le pourcentage en bas à droite ; le jeu n'est pas interrompu.
3. **Contrôle** — l'empreinte SHA-256 est vérifiée avant de garder le fichier.
   Un fichier incomplet est supprimé, une nouvelle tentative aura lieu.
4. **Installation** — à la fermeture, un petit script attend la fin du
   processus, copie le nouvel exécutable par-dessus l'ancien, puis se supprime.
   Le bouton **Redémarrer maintenant** fait la même chose tout de suite.

Si le téléchargement n'a pas eu lieu (machine éteinte, réseau coupé), rien ne se
passe : la version en place continue de fonctionner.

## Demander une vérification

La vérification est automatique, mais elle peut aussi être demandée à la main :
**À propos → MISES À JOUR → « Vérifier les mises à jour »**. Le résultat est
affiché dans la carte, quel que soit le cas :

- « Vous avez la dernière version (1.0.42). »
- « Version 1.0.43 en cours de téléchargement — vous pouvez continuer à jouer. »
- « Version 1.0.43 prête : elle s'installera quand vous fermerez SIRIUS. »
- « Vérification impossible pour le moment — réessayez plus tard. »

Quand une version est prête, un second bouton **Redémarrer pour installer**
apparaît : il ferme, remplace l'exécutable et relance SIRIUS sur la nouvelle
version. Le bandeau en bas à droite fait la même chose.

## Ce qu'il faut configurer une fois

Deux secrets dans **GitHub → Settings → Secrets and variables → Actions** :

| Secret | Valeur |
| --- | --- |
| `SUPABASE_URL` | `https://bhdcohcjnzdtfeisfwj.supabase.co` |
| `SUPABASE_SERVICE_KEY` | la clé `service_role` du projet Supabase |

À chaque build, le workflow :

1. compile avec `-p:Version=1.0.<n° de build>` — c'est ce numéro qui sert de
   comparaison ;
2. dépose `Sirius.exe` dans le bucket public `mises-a-jour` ;
3. écrit la ligne correspondante dans `public.versions` (version, URL, SHA-256).

Sans ces secrets, le build reste vert et les releases GitHub continuent d'être
publiées : seule la mise à jour automatique est inactive.

## Vérifier que ça marche

- `%AppData%\SIRIUS\maj\` contient `Sirius.exe` et `etat.json` une fois le
  téléchargement terminé.
- `%AppData%\SIRIUS\journaux\` (journal de l'application) contient les lignes
  `mise à jour` : version détectée, taille téléchargée, installation.
- L'onglet À propos affiche la version réellement compilée.
