# Application SIRUS pour téléphone

Une application web installable (PWA), servie par le même site :
`https://sirus-bay.vercel.app/mobile.html`.

Elle ne remplace pas le launcher : elle sert à consulter son compte et ses accès
depuis le téléphone.

## Ce qu'elle montre

- La formule en cours, son statut et sa date de fin.
- Les jeux publiés, avec le niveau requis : ceux de la formule sont nets, les
  autres portent un cadenas et le badge de leur palier.
- Le lien vers le site et le Discord, et la déconnexion.

## Se connecter

**1. Par mot de passe** — e-mail et mot de passe du compte SIRUS. La session est
conservée : on ne se reconnecte pas à chaque ouverture.

**2. Par QR code** — sur l'ordinateur, site → *Mon compte* → **Connecter votre
téléphone** → *Afficher le QR code*. On le vise avec l'application
(Android : Chrome lit les QR nativement). La session s'ouvre sans mot de passe.

Le QR contient la session en clair et **expire au bout de deux minutes** : il
n'est affiché que sur votre écran, à destination de votre propre téléphone.
Un code expiré redemande simplement la connexion.

## S'afficher sur le téléphone

Rien à installer depuis un magasin : le site propose un bouton **Application
SIRUS** en bas à droite, uniquement quand la visite vient d'un téléphone. Dans
l'application, *Compte → Installer sur l'écran d'accueil* ajoute l'icône.

## Fichiers

| Fichier | Rôle |
| --- | --- |
| `site/mobile.html` | l'application (une seule page) |
| `site/mobile.webmanifest` | nom, icônes, mode plein écran |
| `site/sw.js` | service worker : coquille hors ligne |
| `site/icon-192.png`, `site/icon-512.png` | icônes, tirées du logo du launcher |

## Limites connues

- La lecture des QR codes dépend du navigateur (`BarcodeDetector`) : Safari sur
  iPhone ne l'expose pas encore, la connexion par mot de passe reste possible.
- Les jeux affichés viennent du catalogue publié par SIRIUS Admin ; les fichiers
  ne se téléchargent pas depuis le téléphone.
