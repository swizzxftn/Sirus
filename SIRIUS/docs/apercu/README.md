# Aperçus de l'interface

Ces images montrent **l'interface telle qu'elle est codée** dans le client WPF
(`SIRIUS/src/Sirius.App`), page par page.

**Ce ne sont pas des captures de `Sirius.exe`.** Elles ont été produites en
reconstituant la même structure avec les mêmes valeurs (couleurs, rayons,
espacements, tailles de police) dans `source.html`, puis en rendant ce fichier
avec un navigateur headless à la taille de la fenêtre réelle (1280 × 820).

Pourquoi : le client est une application **WPF Windows**. Elle ne peut être
exécutée que sur Windows, et aucun Windows n'est disponible dans
l'environnement où ces images ont été générées — seul le runner GitHub Actions
compile les deux `.exe`.

Conséquences à connaître :

- la police utilisée ici est **Inter** (la plus proche disponible hors Windows) ;
  dans l'application, c'est **Segoe UI Variable Display**, comme la maquette
  HTML ;

- les jeux affichés (`Eclipse Protocol`, `Nightfall Requiem`, `Atlas Drift`,
  `Silent Harbour`) sont des **exemples** : le client affiche en réalité
  exactement les fiches publiées dans SIRIUSAdmin, avec leurs vraies jaquettes ;

- les jaquettes sont remplacées par des visuels monochromes + initiales, qui sont
  aussi le repli du client quand une fiche n'a pas d'image.

| Image | Écran |
| --- | --- |
| `01-accueil.png` | Accueil (`Welcome back`), bannière FEATURED, `Recently Played` |
| `02-accueil-complet.png` | Accueil entier, avec `Popular Games` |
| `03-bibliotheque.png` | Bibliothèque : KPI, recherche, filtres, cartes |
| `04-telechargements.png` | Téléchargements : 4 KPI, transferts, historique |
| `05-parametres.png` | Paramètres : onglets verticaux + panneau General |
| `06-compte.png` | Modale `Compte` par-dessus l'accueil |

`source.html` est la page utilisée pour le rendu : elle peut être ouverte dans
n'importe quel navigateur (`?p=home`, `?p=library`, `?p=downloads`,
`?p=settings`, `?p=account`, `&tall=1` pour la page entière).
