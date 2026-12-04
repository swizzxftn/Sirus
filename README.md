# SIRIUS — guide d'utilisation

> **Your downloads. Your universe.**
> Client BitTorrent pour Windows 10/11 x64, avec un vrai moteur **MonoTorrent** embarqué dans le programme.

SIRIUS n'est pas une maquette : chaque téléchargement est exécuté par un moteur BitTorrent réel, dans le processus de l'application. Aucun client externe (qBittorrent, Transmission…) n'est nécessaire.

---

## 1. Prérequis

| Élément | Nécessaire |
|---|---|
| Système | Windows 10 (1809 ou plus récent) ou Windows 11, **64 bits** |
| Runtime .NET | **aucun** — l'exécutable est autonome (self-contained) |
| Espace disque | ~100 Mo pour l'application, plus l'espace de vos téléchargements |
| Droits | utilisateur standard ; aucun droit administrateur |
| Connexion | Internet (BitTorrent + catalogue en ligne). Sans réseau, l'application démarre et garde son catalogue local |

> Le SDK .NET n'est utile que pour **compiler** depuis les sources (voir [`SIRIUS/README.md`](SIRIUS/README.md)). Pour simplement utiliser l'application, rien à installer.

---

## 2. Récupérer et lancer

1. Ouvrez la page [Releases](https://github.com/swizzxftn/SiriuS/releases) du dépôt.
2. Téléchargez **`Sirius.exe`** (~64 Mo) — ou `Sirius-win-x64.zip` si vous préférez l'archive avec la notice.
3. Placez le fichier où vous voulez, puis **double-cliquez dessus**. Aucune installation : c'est un exécutable portable.

Au premier lancement, Windows peut afficher *« Windows a protégé votre PC »* (SmartScreen) : cliquez sur **Informations complémentaires → Exécuter quand même**. C'est normal pour un binaire non signé.

---

## 3. Premier démarrage

- Un écran de démarrage affiche la progression réelle : configuration, interface, moteur BitTorrent, restauration des téléchargements interrompus.
- Le **catalogue** est chargé depuis le serveur (Supabase). S'il est injoignable, le catalogue embarqué dans l'exécutable prend le relais : l'application reste utilisable.
- La fenêtre principale s'ouvre une fois le moteur prêt, avec la page **Accueil**.

---

## 4. Utiliser l'application

### Accueil
La vitrine : la fiche à la une et le catalogue. Cliquez sur une carte pour ouvrir sa fiche détaillée (visuel, description, catégorie, taille, destination).

### Une fiche : INSTALLER ou TÉLÉCHARGER
- **INSTALLER** — la fiche fournit un fichier `.torrent` : le moteur embarqué télécharge réellement les données auprès des pairs.
- **TÉLÉCHARGER** — la fiche fournit un fichier hébergé : récupération HTTP classique, sans torrent.
- **INSTALLER (source requise)** — aucune source n'est disponible pour cette fiche ; elle doit être ajoutée dans le catalogue (voir §7).
- Le bouton **Dossier** ouvre le dossier de destination.

### Téléchargements
Chaque ligne affiche l'état réel (connexion, téléchargement, pause, vérification, terminé, erreur), le pourcentage, le débit, les pairs/sources et l'état des trackers.

| Bouton | Effet |
|---|---|
| **Pause** / **Reprise** | suspend ou relance le transfert, sans perdre les données déjà reçues |
| **Vérifier** | relit les pièces sur le disque et recalcule leur empreinte |
| **Annoncer** | force une annonce aux trackers (utile quand le nombre de pairs reste à 0) |
| **Dossier** | ouvre le dossier du téléchargement |
| **Annuler** | retire le téléchargement de la liste |
| **Nettoyer les terminés** | vide la liste des transferts achevés (les fichiers restent sur le disque) |

Un téléchargement interrompu (fermeture, coupure) est **repris automatiquement** au démarrage suivant.

### Accueil — installer
Le catalogue complet, en cartes identiques à celles de la bibliothèque. Un clic ouvre la fiche, d'où part l'**installation**. Sans abonnement couvrant le niveau du jeu, l'installation est refusée avec un message explicite.

### Bibliothèque — lancer et désinstaller
Les contenus réellement installés, et **eux seuls** — le catalogue complet reste sur l'accueil. Cartes identiques à celles de l'accueil (visuel, nom, taille, palier).

Un clic sur une carte ouvre **la même fiche que l'accueil**, mais adaptée à un contenu déjà installé :
- **JOUER** à la place d'INSTALLER (SIRIUS lève le verrou du fichier, démarre le programme, puis le remet en place) ;
- **DÉSINSTALLER** à la place du dossier de destination, avec fenêtre de confirmation puis suppression réelle ;
- **RETOUR** pour fermer, et l'icône dossier pour ouvrir l'emplacement.

Sans visuel dans la fiche, la carte affiche les initiales du contenu : jamais une case vide.

### Paramètres
Tout ce qui touche au compte se trouve ici :
- **Compte et abonnement** : e-mail, mot de passe, connexion, création de compte, vérification, déconnexion ; niveau en cours et **date d'expiration** ; boutons de paiement en ligne pour changer de niveau.
- **Téléchargements** : dossier de destination, nombre de téléchargements simultanés (1 à 10), verrouillage des programmes téléchargés.
- **Débit** : aucune limite, aucun pourcentage — le moteur travaille toujours à plein débit (500 connexions, 250 par torrent, 16 slots d'envoi, 64 Mo de cache disque).
- **Interface et comportement** : démarrage avec Windows, animations, mode animations réduites.
- **Stockage et moteur** : dossier des données, taille du cache, version du moteur, port d'écoute, état du DHT, bouton pour vider le cache.

### À propos
Version, moteur utilisé, port d'écoute, état du DHT et chemin des données.

---

## 4 quater. Le site et l'application partagent les mêmes comptes

Le site public ([`SIRIUS/site/index.html`](SIRIUS/site/index.html)) et le client
utilisent **le même projet Supabase**, donc les mêmes comptes (`auth.users`) :
un abonnement acheté sur le site ouvre les jeux du palier correspondant dans
l'application.

- **SQL** : [`SIRIUS/supabase/installation.sql`](SIRIUS/supabase/installation.sql),
  section **9. SITE WEB** — elle crée les vues `profiles` et `subscriptions`
  attendues par le site, mappées sur `profils` et `abonnements`.
- **Clé** : la clé `anon public` se colle dans `CONFIG.supabaseAnonKey`
  (jamais la `service_role` dans une page web).
- **Détails, rôles et sécurité** : [`SIRIUS/docs/SITE-ET-APPLICATION.md`](SIRIUS/docs/SITE-ET-APPLICATION.md).

## 4 bis. Abonnement, niveaux et authentification

**Installation SQL** : un seul fichier, [`SIRIUS/supabase/installation.sql`](SIRIUS/supabase/installation.sql).
Supabase → SQL Editor → New query → coller → Run. Il crée le catalogue, le stockage, les comptes,
les abonnements et les liens de paiement, et il est relançable sans risque.
Côté tableau de bord : **Authentication → Providers → Email** activé ; pour tester sans e-mail,
désactivez **Confirm email** (sinon chaque inscription demande un clic dans la boîte mail).

L'application est verrouillée : **les programmes téléchargés ne se lancent que depuis SIRIUS**, et seulement avec un abonnement en cours de validité. Trois paliers existent, et **chaque fiche porte son palier** (réglé sur le serveur, colonne `niveau` du catalogue : 1, 2 ou 3).

| Palier | `niveau` | Contenu couvert |
|---|---|---|
| **Basic** | 1 | petits jeux |
| **Plus** | 2 | petits **et** moyens jeux |
| **Max** | 3 | tous les jeux |

- **Compte** : création de compte et connexion par e-mail / mot de passe (Supabase Auth). Le mot de passe n'est jamais stocké par l'application ; le jeton de session est rafraîchi automatiquement.
- **Paiement SumUp** : les boutons « S'abonner » ouvrent la page de paiement SumUp du niveau choisi. Après encaissement, l'abonnement s'active côté serveur ; « Vérifier l'abonnement » le constate immédiatement.
- **Connexion obligatoire** : au démarrage, une page d'authentification plein écran couvre l'application. Le catalogue reste invisible tant que vous n'êtes pas connecté.
- **Contrôle d'accès** : l'**installation** (accueil) et le **lancement** (bibliothèque) vérifient le palier du contenu contre celui de l'abonnement. Sans le palier requis, les boutons `Installer` et `Jouer` sont **grisés** (accueil, bibliothèque et fiche) et ne réagissent pas au clic. Les jeux **déjà installés** gardent le palier mémorisé à l'installation : ils restent verrouillés même si leur fiche disparaît du catalogue.
- **Verrouillage du fichier** : un refus d'**exécution**, d'**écriture** et de **suppression** est posé sur chaque `.exe` téléchargé. L'Explorateur ne peut donc ni le lancer, ni le modifier, ni le déplacer ; SIRIUS lève ces droits le temps du lancement, puis les remet.

### Mettre le paiement en service (SumUp)
1. Créez trois **liens de paiement** dans votre compte SumUp — un par niveau.
2. Enregistrez-les dans la table `public.liens_paiement` (exemple fourni en fin de
   [`SIRIUS/supabase/installation.sql`](SIRIUS/supabase/installation.sql)).
3. Après chaque paiement encaissé, activez l'abonnement correspondant :
   ```sql
   update public.abonnements
      set statut = 'actif', niveau = 2, fin = now() + interval '30 days'
    where user_id = (select id from auth.users where email = 'client@exemple.fr');
   ```
   Le client le constate via **Paramètres → Vérifier l'abonnement**.

> Aucun paiement n'est simulé : sans lien renseigné, le bouton répond
> « paiement indisponible ». L'encaissement et les reçus sont gérés par SumUp ;
> l'application ne voit ni ne conserve aucune donnée bancaire.
>
> **Limite assumée** : avec de simples liens de paiement, SumUp ne transmet pas
> l'identité du compte. L'activation reste donc manuelle, ou dépend d'un outil
> serveur que vous branchez vous-même (webhook SumUp).

## 5. Où vont les fichiers

| Contenu | Emplacement |
|---|---|
| Téléchargements | le dossier choisi dans **Paramètres** (par défaut : `%USERPROFILE%\Downloads\SIRIUS\<nom du contenu>`) |
| Réglages, bibliothèque, reprise | `%APPDATA%\SIRIUS` (`settings.json`, `downloads.json`, `library.json`, `catalog-links.json`, `recent.json`) |
| Cache du moteur, `.torrent` importés | `%APPDATA%\SIRIUS\cache` et `%APPDATA%\SIRIUS\torrents` |
| Journaux | `%APPDATA%\SIRIUS\logs` |

Rien n'est écrit dans le dossier de l'application : vous pouvez déplacer `Sirius.exe` sans perdre vos réglages.

**Désinstallation** : supprimez `Sirius.exe`, puis le dossier `%APPDATA%\SIRIUS`. Si vous aviez activé le démarrage automatique, décochez-le d'abord dans les Paramètres.

---

## 6. Obtenir un bon débit

L'application ne peut pas créer de sources. Trois leviers, dans l'ordre d'importance :

1. **Les sources du torrent** — un torrent avec 9 sources plafonne naturellement ; c'est le facteur n°1.
2. **Le port d'écoute** — activez l'UPnP sur le routeur (ou redirigez le port affiché dans *Paramètres → Écoute réseau*) pour accepter des connexions entrantes, donc plus de pairs.

SIRIUS n'applique aucune limite : un débit faible vient toujours des sources, du pair-à-pair ou du réseau, jamais de l'application.

Si le débit reste à 0 avec des pairs visibles : cliquez sur **Annoncer**, puis **Vérifier**. Le résumé des trackers, sous chaque téléchargement, indique si les annonces aboutissent.

---

## 7. Administrer le catalogue (SIRIUSAdmin.exe)

Deux exécutables sont livrés :

| Fichier | Rôle |
| --- | --- |
| `Sirius.exe` | le client : catalogue, installation, téléchargements, bibliothèque |
| `SiriusAdmin.exe` | l'administration : gère exactement ce que le client affiche |

1. **Clé API** : collez la clé `service_role` du projet (Supabase →
   *Project Settings → API*). Elle n'est jamais enregistrée sur le disque.
2. **Charger le catalogue en ligne** : la liste de l'atelier devient celle du
   client, fiche par fiche.
3. **Nouvelle fiche** → titre, catégorie, description, niveau d'abonnement
   requis, « à la une », visuel, fichier `.torrent`, et — si besoin — un fichier
   en téléchargement direct.
4. **Publier sur Supabase** : **tous les fichiers du poste sont envoyés sur le
   serveur** (visuel `jpg`/`png`, `.torrent`, fichier direct). Le serveur ne
   référence jamais un chemin local : le client télécharge depuis le bucket
   `sirius`.
5. **Supprimer** une fiche la retire du catalogue, purge ses fichiers du bucket,
   et le client ne l'affiche plus.

Le client n'ajoute **aucune fiche de son côté** : un seul jeu dans l'admin =
un seul jeu dans le client, et un catalogue vide reste vide.

Sans poste Windows, les mêmes opérations existent en SQL (section 7 de
[`SIRIUS/supabase/installation.sql`](SIRIUS/supabase/installation.sql)) :
`select public.sirius_publier_fiche(...)` et `select public.sirius_supprimer_fiche('id');`.

---

## 8. Dépannage

| Symptôme | Cause probable et solution |
|---|---|
| Le pourcentage reste à 0,00 % | torrent volumineux : la première pièce peut prendre plusieurs secondes. Vérifiez le débit et les sources |
| 0 pair, « sources : 0 » | trackers muets ou torrent ancien : **Annoncer**, vérifier le résumé des trackers, contrôler le pare-feu |
| Débit inférieur à la ligne | le pair-à-pair plafonne selon les sources ; SIRIUS ne bride rien |
| « Espace disque insuffisant » | libérez de la place, ou changez de dossier de destination |
| Le catalogue n'affiche qu'une fiche | serveur injoignable : l'application utilise le catalogue embarqué. Vérifiez la connexion puis relancez |
| Le catalogue reste vide | la fiche n'existe pas côté Supabase : vérifiez `select * from public.catalogue;` puis relancez l'application |
| L'admin refuse d'écrire | la clé collée est la clé `anon` : utilisez la clé `service_role` (Project Settings → API) |
| L'application ne démarre pas | Windows 10 trop ancien (1809 minimum), ou antivirus bloquant : ajoutez une exception |

Les journaux détaillés se trouvent dans `%APPDATA%\SIRIUS\logs`.

---

## 9. Légal

SIRIUS ne fournit **aucun contenu**. Il ne contient ni média, ni torrent, ni lien vers des œuvres protégées : le catalogue est alimenté par vous, sur Supabase ou votre propre serveur.

Utilisez uniquement des fichiers `.torrent` et des liens magnet dont la distribution est autorisée : logiciels libres, médias sous licence libre, données publiques. Un fichier `.torrent` ne contient aucune donnée du contenu — seulement les métadonnées et les adresses des pairs.

MonoTorrent est distribué sous licence MIT (© Alan McGovern et contributeurs). Les polices embarquées (Sora, Manrope) sont sous SIL Open Font License 1.1.

---

## 10. Pour les développeurs

Compilation, structure du code, tests et détails d'implémentation : [`SIRIUS/README.md`](SIRIUS/README.md) et [`SIRIUS/docs/VALIDATION.md`](SIRIUS/docs/VALIDATION.md).

```bat
cd SIRIUS
BUILD.bat        :: restauration, compilation Release, tests, publication single-file
```

Résultat : `SIRIUS/FINAL/Sirius.exe`, un exécutable unique sans DLL externe.
