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

## Politique d'utilisation

Au premier lancement, l'application affiche la **politique d'utilisation** avec
deux boutons : *J'accepte* et *Je refuse*. Rien ne s'ouvre avant l'acceptation ;
le refus est enregistré à l'écran et l'on peut revenir sur sa décision.

Le texte complet est publié à `/conditions.html`. L'acceptation est mémorisée
sur l'appareil (`sirus.conditions`, version `1.0`) : si le document change de
version, la question est reposée. Le site applique la même règle avec un voile
d'accueil.

## Se connecter

**1. Par mot de passe** — e-mail et mot de passe du compte SIRUS. La session est
conservée : on ne se reconnecte pas à chaque ouverture.

**2. Par QR code** — sur l'ordinateur : site → *Mon compte* → **Connecter votre
téléphone** → *Afficher le QR code*. On le vise avec le téléphone ; la session
s'ouvre sans mot de passe.

Le QR contient un lien : l'appareil photo du téléphone le reconnaît et ouvre
l'application directement (Android comme iPhone). La lecture depuis l'application
elle-même n'existe que sur Android — sur iPhone, Safari ne l'expose pas, et
l'application l'explique au lieu d'afficher une erreur.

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

## Connexion par QR depuis la carte de connexion du site

Le site propose aussi « Se connecter avec un QR code » sous le bouton *Se connecter*.

- **Téléphone (Android)** : le bouton ouvre la caméra et lit le QR affiché dans
  l'espace compte d'un appareil déjà connecté ; la session est appliquée et
  l'espace s'ouvre.
- **Téléphone (iPhone)** : Safari ne lit pas les QR dans le navigateur ; le site
  renvoie vers l'appareil photo, qui ouvre le lien et connecte le compte.
- **Ordinateur** : pas de caméra — le panneau explique d'où vient le QR
  (`Espace compte` → *Connecter votre téléphone*) et affiche un QR pour ouvrir
  l'application sur le téléphone.

Un QR expiré (plus de deux minutes) ou étranger à SIRUS est refusé avec un
message explicite.
