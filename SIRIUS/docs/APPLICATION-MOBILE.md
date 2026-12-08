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

## Connexion de l'ordinateur par QR code

Sous le bouton *Se connecter*, le site propose **Se connecter avec un QR code**.
Le principe est celui de WhatsApp Web : c'est le téléphone qui ouvre le PC.

1. Sur le PC, on clique : le site crée une demande (code de huit caractères) et
   affiche un QR **court** — `…/mobile.html#pair=XXXXXXXX` — avec un compte à
   rebours de deux minutes.
2. On le scanne avec l'appareil photo du téléphone. L'application s'ouvre sur
   **« Connecter cet ordinateur ? »**.
3. On touche *Autoriser* : l'application dépose sa session, le PC la récupère
   en une seconde, se connecte et efface la demande.

Refuser ne donne aucun accès. Un code expiré (deux minutes) ou déjà utilisé ne
livre rien.

### Activation indispensable (une fois)

Cette fonction repose sur la table `public.sirus_paires`. Il faut exécuter
**la section 14** de `supabase/installation.sql` (ou le fichier
`supabase/paires.sql`) dans Supabase → SQL Editor. Sans elle, le bouton affiche
un message d'attente explicite : c'est le seul endroit où le téléphone peut
déposer la session que le PC viendra chercher.

## Le client Windows fait la même chose

La page de connexion du launcher propose **Se connecter avec un QR code** sous
les champs mot de passe. Même principe, même code, même table :

1. le client crée la demande et affiche le QR (`SiriusCloud.Site` + `#pair=…`) ;
2. le téléphone scanne, touche *Autoriser* ;
3. le client récupère la session (`/rest/v1/sirus_paires`), lit le profil
   (`/auth/v1/user`), applique les jetons dans les réglages chiffrés par Windows
   puis vérifie l'abonnement. La demande est effacée.

Le lien du QR est aussi affiché en clair sous l'image : si le service d'image
ne répond pas, il suffit de l'ouvrir depuis le téléphone.
