# SIRIUS — comment ça marche

> **Your downloads. Your universe.**

SIRIUS est un ensemble de quatre morceaux qui partagent le même compte : un
**launcher Windows**, un **site web**, une **application pour téléphone** et une
**console d'administration**. Un abonnement pris d'un côté ouvre les jeux de
l'autre, sans rien ressaisir.

Ce document décrit le fonctionnement, pas l'installation. Pour compiler,
déployer ou exécuter les scripts : [`SIRIUS/README.md`](SIRIUS/README.md) et
[`SIRIUS/docs/`](SIRIUS/docs/).

---

## 1. Les quatre pièces

| Pièce | Rôle |
|---|---|
| **Le launcher** (Windows) | catalogue, installation, téléchargements, bibliothèque, lancement des jeux |
| **Le site** | vitrine, formules, commande numérotée, espace compte, codes d'activation |
| **L'application mobile** | votre compte et vos jeux dans la poche, installable sur l'écran d'accueil |
| **L'administration** | catalogue, commandes, codes, réglages — réservée à l'administrateur |

Tout s'appuie sur un même service en ligne : les comptes, le catalogue, les
abonnements et les commandes y vivent. Aucune des pièces ne détient de secret
d'administration : elles ne peuvent lire que ce que les règles du serveur
autorisent.

---

## 2. Un seul compte

L'identité est la même partout : adresse e-mail et mot de passe.

- **Le launcher** ne montre rien avant la connexion. Une page plein écran couvre
  l'application tant que le compte n'est pas ouvert.
- **Le site** laisse voir la vitrine, mais l'espace compte et les jeux demandent
  la connexion.
- **L'application mobile** garde la session : on ne se reconnecte pas à chaque
  ouverture.

Le mot de passe n'est jamais conservé par les applications : seul le jeton de
session l'est, chiffré par Windows côté launcher.

### Se connecter en scannant un QR code

Le PC affiche un QR code, le téléphone — déjà connecté — l'autorise, et le PC
s'ouvre sur le compte. C'est le principe de WhatsApp Web, appliqué à SIRIUS.

1. Sur le PC : **Se connecter avec un QR code**.
2. On scanne avec l'appareil photo du téléphone.
3. Le téléphone affiche « Connecter cet ordinateur ? » → **Autoriser**.

Le code ne vit que deux minutes, ne contient aucune donnée de session, et
s'efface dès qu'il a servi. Refuser ne donne aucun accès. Sur iPhone, c'est
l'appareil photo du système qui ouvre le lien — le navigateur, lui, ne sait pas
lire les QR codes.

---

## 3. Les formules et les paliers

Trois formules, facturées au mois, TVA incluse.

| Formule | Prix | `niveau` | Ce qu'elle ouvre |
|---|---|---|---|
| **Basic** | 1 € / mois | 1 | les petits jeux |
| **Plus** | 3 € / mois | 2 | les petits **et** les moyens |
| **Max** | 5 € / mois | 3 | tout le catalogue |

Chaque fiche du catalogue porte un **niveau** (1, 2 ou 3), réglé par
l'administrateur. Le contrôle est **strict** : une formule de niveau 2 n'ouvre
pas un jeu de niveau 3.

- Le bouton **Installer** est grisé quand le palier ne suffit pas, avec une
  infobulle qui dit lequel il faudrait.
- Un jeu **déjà installé** garde le palier mémorisé à l'installation : même si
  sa fiche disparaît du catalogue, il reste verrouillé tant que l'abonnement ne
  couvre pas ce niveau.
- Le statut de l'abonnement et sa date de fin sont lisibles partout : launcher,
  site, application mobile.

---

## 4. Commander, puis activer

L'abonnement ne s'achète pas directement sur le site : il s'obtient par un
**code d'activation**, commandé sur le Discord officiel.

**Côté client**

1. Dans les formules, **Commander Plus sur Discord** (ou Basic, ou Max).
2. Le site crée la commande et affiche son **numéro** — `SIR-XXXXXX` — avec un
   bouton pour le copier.
3. Ce numéro se colle dans un **ticket du salon #key**, sur le Discord.

**Côté administrateur**

La commande arrive dans *Administration → Commandes*, avec son numéro, la
formule, le montant et le compte. Elle peut être recherchée, ouverte en fiche
détaillée, et son état fait avancer les choses :

`En attente` → `En cours` → `Validée` (trente jours ouverts au compte) ou
`Refusée`.

Le client suit cet état dans **Mon compte → Mes commandes**.

Le code d'activation, lui, se crée dans l'onglet *Codes* : formule, durée,
nombre d'utilisations. Il est à usage limité et porte une date de fin. Saisi
dans l'espace compte, il ouvre l'abonnement immédiatement — et le launcher le
constate à la vérification suivante.

---

## 5. Le catalogue

Le catalogue est **unique** : celui que l'administrateur publie est exactement
celui que voient le launcher, le site et le téléphone. L'application n'ajoute
jamais de fiche de son côté, et un catalogue vide reste vide.

Chaque fiche porte un titre, une catégorie, une description, un visuel, un
niveau d'abonnement, et une source : un fichier `.torrent`, un fichier en
téléchargement direct, ou les deux.

- Sur l'accueil, les fiches cochées **« à la une »** remplissent la rangée du
  haut. Toutes les autres descendent dans **All games**, plus bas : aucun jeu
  publié n'est introuvable.
- La recherche filtre le catalogue par titre ou par catégorie, en direct.
- Sans visuel, la carte affiche les initiales du jeu — jamais une case vide.
- Une fiche marquée **compte à rebours** avec une date de sortie n'apparaît pas
  dans les rangées : elle occupe une grande carte centrée, avec les jours,
  heures, minutes et secondes avant la sortie à la place du bouton **Installer**.
  Le site a sa page **À venir** pour la même annonce.

---

## 6. Installer et télécharger

Un clic sur **INSTALLER** ouvre un vrai transfert, exécuté par un moteur
BitTorrent embarqué dans le programme. Aucun client externe n'est nécessaire.

| Situation | Ce qui se passe |
|---|---|
| La fiche fournit un `.torrent` | téléchargement pair-à-pair réel |
| La fiche fournit un fichier hébergé | récupération HTTP classique |
| Aucune source | le bouton l'annonce, la fiche doit être complétée |

Pendant le transfert, chaque ligne affiche l'état réel : connexion,
téléchargement, pause, vérification, terminé, erreur — avec le pourcentage, le
débit, les pairs et l'état des trackers.

Quatre boutons agissent sur un transfert :

- **Pause / Reprise** — sans perdre les données déjà reçues ;
- **Vérifier** — relit les pièces sur le disque et recalcule leur empreinte ;
- **Annoncer** — force une annonce aux trackers, utile quand les pairs restent à
  zéro ;
- **Annuler** — retire le transfert de la liste.

Un transfert interrompu par une fermeture ou une coupure **reprend tout seul** au
démarrage suivant.

### Les fins difficiles

Les dernières pièces d'un torrent sont les plus rares. SIRIUS ne laisse pas
croire que tout va bien :

- le **temps restant** n'est affiché que s'il veut dire quelque chose ; sous
  16 Ko/s, à 99,9 %, ou quand plus rien ne bouge, il cède la place à
  *Ralenti…*, *Finalisation…* ou *En attente des derniers blocs* ;
- quand rien n'avance pendant quarante-cinq secondes, une **annonce de secours**
  est relancée vers les trackers ;
- la fin réelle du transfert est détectée par le moteur, pas par un pourcentage
  arrondi : un fichier complet passe en *Terminé* et rejoint l'historique.

---

## 7. La bibliothèque et le lancement

La bibliothèque ne contient que les jeux **réellement installés**. Le catalogue
complet reste sur l'accueil.

Un jeu installé s'ouvre depuis sa carte :

- **JOUER** — SIRIUS lève le verrou du fichier, démarre le programme, puis le
  remet en place ;
- **DÉSINSTALLER** — après confirmation, les fichiers sont supprimés ;
- l'icône dossier ouvre l'emplacement.

Chaque exécutable téléchargé est **verrouillé** en écriture et en suppression :
l'Explorateur Windows ne peut ni le lancer, ni le modifier, ni le déplacer. Seul
SIRIUS le déverrouille, le temps du lancement.

---

## 8. L'administration

Derrière une connexion administrateur, le site expose :

| Onglet | Contenu |
|---|---|
| **Vue d'ensemble** | comptes, abonnés, revenu mensuel estimé, répartition des formules |
| **Abonnés** | activer, couper, prolonger, changer de formule ou de rôle |
| **Commandes** | recherche, fiche détaillée, avancement des états |
| **Codes** | création de codes d'activation, durée, usages, désactivation |
| **Réglages** | lien Discord, lien de téléchargement, visuel, tarifs |

Le catalogue, lui, se gère depuis `SIRIUSAdmin.exe` : fiches, visuels, fichiers
`.torrent`, mise à la une, niveau requis, publication. Tout fichier publié part
sur le serveur ; le client ne référence jamais un chemin local.

---

## 9. Où vivent les données

| Donnée | Emplacement |
|---|---|
| Comptes, catalogue, abonnements, commandes | le service en ligne (Supabase) |
| Réglages, bibliothèque, reprise des transferts | `%APPDATA%\SIRIUS` |
| Jeux téléchargés | le dossier choisi dans les Paramètres |
| Journaux | `%APPDATA%\SIRIUS\logs` |

`Sirius.exe` est portable : rien n'est écrit à côté de l'exécutable, on peut le
déplacer sans perdre ses réglages.

---

## 10. Ce que SIRIUS ne fait pas

- **Il ne fournit aucun contenu.** Ni média, ni torrent, ni lien vers une œuvre
  protégée : le catalogue est alimenté par l'administrateur.
- **Il ne simule aucun paiement.** Les accès passent par des codes, pas par une
  caisse factice.
- **Il ne contourne pas son propre contrôle.** Un palier insuffisant grise le
  bouton, et le verrou du fichier ne s'ouvre que par le launcher.
- **Il n'affiche aucun identifiant** en clair à l'écran, et ne transmet jamais de
  donnée bancaire — aucun paiement ne transite par le site.

---

## 11. Pour aller plus loin

| Sujet | Document |
|---|---|
| Compilation, structure, tests | [`SIRIUS/README.md`](SIRIUS/README.md) |
| Le site et l'application, comptes partagés | [`SIRIUS/docs/SITE-ET-APPLICATION.md`](SIRIUS/docs/SITE-ET-APPLICATION.md) |
| L'application mobile et le QR code | [`SIRIUS/docs/APPLICATION-MOBILE.md`](SIRIUS/docs/APPLICATION-MOBILE.md) |
