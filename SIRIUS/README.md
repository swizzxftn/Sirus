# SIRIUS

> **Your downloads. Your universe.**

Application de bureau **native Windows 10/11 x64** : WPF, XAML, MVVM, .NET 8 et moteur BitTorrent **MonoTorrent** embarqué dans le processus. Ce n'est ni une maquette, ni une page web encapsulée : l'interface est du XAML WPF compilé, l'emblème est une géométrie 3D réelle et les téléchargements sont exécutés par un vrai moteur BitTorrent.

---

## 1. Exigences

| Élément | Version |
|---|---|
| Windows | 10 (1809+) ou 11, x64 |
| SDK .NET | 8.0 (ou supérieur, pour compiler) |
| Runtime .NET | **aucun** pour l'exécutable publié (self-contained) |

L'exécutable produit par `BUILD.ps1` dans `FINAL/` est autonome : il embarque le runtime .NET, WPF, MonoTorrent et les ressources graphiques. Aucun client BitTorrent externe (qBittorrent, Transmission…) n'est nécessaire.

> **État vérifié** : la solution a été compilée et testée sur un runner **Windows** (GitHub Actions, SDK .NET 8) — compilation Release, tests xunit et publication self-contained single-file réussies. `Sirius.exe` (68,2 Mo), `Sirius-win-x64.zip` (application + notice) et `SHA256SUMS.txt` sont téléchargeables depuis la release [`sirius-v1.0.0`](https://github.com/swizzxftn/SiriuS/releases/tag/sirius-v1.0.0). En local, `BUILD.bat` régénère `FINAL/Sirius.exe` (le binaire n'est pas versionné dans Git).

## 1 bis. SIRIUSAdmin.exe — l'administration du client

La release contient **deux exécutables** :

| Fichier | Rôle |
| --- | --- |
| `Sirius.exe` | client : catalogue, installation, téléchargements, bibliothèque |
| `SiriusAdmin.exe` | administration : gère exactement le catalogue affiché par le client |

1. lancez `SiriusAdmin.exe` ;
2. **collez la clé `service_role`** du projet (Supabase → *Project Settings →
   API*), puis **Charger le catalogue en ligne** : la liste de l'atelier devient
   celle du client ;
3. **Nouvelle fiche** ou modification : titre, catégorie, description, niveau
   requis, « à la une », visuel, `.torrent`, fichier direct facultatif ;
4. **Publier sur Supabase** : **tous les fichiers choisis sur le poste sont
   envoyés sur le serveur** — visuels `jpg`/`png`/`webp`, `.torrent`, fichiers
   directs — puis la fiche est écrite dans `catalogue`. Aucun chemin local n'est
   publié : le client lit tout depuis le bucket `sirius` ;
5. **Supprimer** une fiche : elle part du catalogue, ses fichiers sont purgés du
   bucket, le client ne l'affiche plus.

La clé n'est jamais enregistrée sur le disque ; elle n'est utilisée que pour les
requêtes de publication. Le client, lui, n'utilise que la clé publique `anon`
(lecture seule) et **n'ajoute aucune fiche de démonstration** : un seul jeu dans
l'admin = un seul jeu dans le client.

Sans poste Windows, les mêmes opérations existent en SQL (section 7 de
[`supabase/installation.sql`](supabase/installation.sql)).

## 1 ter. Catalogue hébergé sur Supabase

Le catalogue peut aussi vivre **en ligne** : l'application interroge votre projet Supabase au démarrage, télécharge les visuels et les `.torrent` à la demande, puis les associe exactement comme un catalogue embarqué. Sans réseau, le catalogue local reste actif.

1. Créez un projet sur [supabase.com](https://supabase.com).
2. **SQL Editor → New query** : collez [`supabase/installation.sql`](supabase/installation.sql) et exécutez-le. Il crée la table `public.catalogue`, le bucket public `sirius` et les politiques de lecture pour la clé `anon`.
3. **Storage → sirius** : déposez vos visuels et vos fichiers `.torrent`. Chaque fichier obtient une URL publique de la forme `https://<projet>.supabase.co/storage/v1/object/public/sirius/<fichier>`.
4. **Table editor → catalogue** : ajoutez une ligne par fiche — `id`, `title`, `category`, `description`, `cover_url`, `torrent_url`, `size_bytes`, `featured`.
5. Dans SIRIUS, **rien à configurer** : l'URL et la clé publique `anon` sont compilées dans l'application et le catalogue se charge au démarrage. Cette configuration n'est **pas exposée dans l'interface** ; pour la changer, modifiez `remoteCatalogUrl` / `remoteCatalogKey` dans `%APPDATA%\SIRIUS\settings.json`.

Le projet est **préconfiguré** : l'URL et la clé publique `anon` sont compilées dans `Sirius.exe` et le catalogue en ligne est actif par défaut.

**Publier depuis SIRIUSAdmin.exe** : les visuels et les `.torrent` sont déposés dans le bucket `sirius`, puis la fiche est écrite dans `catalogue`. Le client affiche les changements au démarrage suivant, sans recompilation. La clé publique `anon` ne peut pas écrire : seuls l'éditeur SQL et votre compte administrateur le peuvent.

**Flux par défaut (recommandé)** : une fiche n'a besoin que d'un **`.torrent`**. À la publication, il part dans le bucket `sirius`, la ligne `catalogue` reçoit `torrent_url`, et le client le récupère en HTTPS au démarrage avant de confier le téléchargement au moteur embarqué. Si la récupération échoue (réseau coupé), elle est retentée au moment où l'utilisateur clique sur INSTALLER.

**Téléchargement direct (facultatif, sans torrent)** : le champ « Fichier à héberger » accepte n'importe quel fichier. À la publication, il part dans le bucket `sirius` et la fiche reçoit une URL `file_url`. Le client la voit dans le catalogue, affiche **TÉLÉCHARGER** et récupère le fichier en HTTPS — aucun pair, aucun tracker, aucun `.torrent` : c'est un téléchargement HTTP ordinaire, avec avancement, pause, reprise et reprise du fichier dans le dossier de destination.

Précisions utiles :

- la clé `anon` est **publique par conception** ; ce sont les politiques RLS du fichier SQL qui limitent la lecture (aucune écriture depuis l'application) ;
- le format accepté est celui d'une table Supabase **ou** d'un simple fichier `catalog.json` servi en HTTPS (même structure que la table `catalogue`) — dans ce cas, la clé n'est pas nécessaire ;
- `size_bytes` est facultatif : il sert à afficher la taille avant le téléchargement.

## 1 quater. Débit maximal

**Paramètres → Téléchargements → Débit maximal (sans limite)** supprime la limite Sirius Free et le plafond d'envoi, et pousse le moteur à 500 connexions (250 par torrent), 60 connexions semi-ouvertes, 16 slots d'envoi et 64 Mo de cache disque.

Au-delà de ces réglages, la vitesse dépend de trois choses hors de l'application : le nombre de sources réellement connectables sur le torrent, la redirection du port d'écoute sur le routeur (UPnP activé = plus de pairs entrants, donc plus vite) et votre ligne. Le mode débit maximal ne crée pas de sources.

## 2. Construire l'exécutable

Depuis `SIRIUS/`, sur Windows :

```bat
BUILD.bat
```

ou

```powershell
powershell -ExecutionPolicy Bypass -File .\BUILD.ps1
```

Le script :

1. vérifie la présence du SDK .NET 8 ;
2. restaure les dépendances NuGet (MonoTorrent 3.0.2, xunit) ;
3. compile la solution en **Release** ;
4. exécute les tests (`-NoTests` pour les ignorer) ;
5. publie en `win-x64`, `SelfContained=true`, `PublishSingleFile=true` ;
6. vérifie que `Sirius.exe` existe, pèse plus de 1 Mo et qu'aucune DLL externe ne subsiste ;
7. crée `FINAL/` et y copie **uniquement** `Sirius.exe`.

Résultat attendu :

```
SIRIUS/FINAL/Sirius.exe
```

Options : `BUILD.bat -NoTests`, `BUILD.ps1 -NoTests -NoPause`.

> La publication n'est valide qu'après exécution réelle du script sur Windows. Aucun résultat de compilation n'est simulé dans ce dépôt.

## 3. Structure

```
SIRIUS/
├── SIRIUS.sln
├── BUILD.bat
├── BUILD.ps1
├── README.md
├── FINAL/                       # Sirius.exe (après BUILD)
├── src/
│   ├── Sirius.Core/             # modèles, configuration, stockage, services
│   │   ├── Common/              # MVVM de base, formatage des tailles
│   │   ├── Models/              # préférences, téléchargements, bibliothèque
│   │   ├── Configuration/       # %APPDATA%\SIRIUS, JsonStore, préférences
│   │   ├── Storage/             # bibliothèque, dépôt des téléchargements, cache
│   │   └── Services/            # catalogue, compte, SpeedLimitService
│   ├── Sirius.Torrent/          # moteur MonoTorrent embarqué
│   └── Sirius.App/              # application WPF
│       ├── App/                 # démarrage, composition
│       ├── Views/               # fenêtres et pages XAML
│       ├── ViewModels/          # MVVM
│       ├── Controls/            # logo 3D, bouton hamburger
│       ├── Animations/          # storyboards et easings partagés
│       ├── Converters/          # convertisseurs de liaison
│       ├── Assets/              # visuels locaux, icône, covers
│       ├── Resources/           # thème noir/blanc, styles
│       └── Configuration/       # métadonnées de l'application
└── tests/
    └── Sirius.Tests/            # xunit : formatage, préférences, limites, torrent
```

## 4. Fonctionnalités

### Interface

- Fenêtre **1180 × 780**, minimum **1000 × 660**, centrée, redimensionnable, barre de titre personnalisée, coins arrondis, ombre.
- Thème noir profond avec halo froid, grille technique discrète et filet lumineux sous la barre titre.
- **Boutons transparents à contour blanc**, halo bleu froid au survol, libellés toujours lisibles (aucun aplat blanc).
- Typographie **premium embarquée** : *Sora* (Bold / SemiBold) pour la marque et les titres, *Manrope* (Regular / Medium / Bold) pour le texte d'interface — licence SIL OFL 1.1, aucune installation requise sur la machine cible.
- **Logo 3D réel** : étoile à huit branches biseautée, anneau orbital et cœur stellaire générés en `MeshGeometry3D`, matière chromée (diffuse + spéculaire + émissive), éclairage directionnel animé.
- Entrée du logo **horizontale de droite à gauche** avec rotation 3D (`Rotation3DY` 82° → 0°), décélération (Quartic/Quintic ease-out) et stabilisation (micro-oscillation puis repos), puis mouvement résiduel et reflets évolutifs.
- Séquence de démarrage réelle : fond noir, entrée du logo, titre, slogan, progression et libellés d'étapes correspondant à l'initialisation effective (configuration, interface, moteur, restauration, accueil). Aucun délai artificiel : l'attente correspond à la fin réelle de l'animation d'entrée.
- **Barre latérale fixe** de 232 px : marque et état « EN LIGNE », entrées `HOME`, `TÉLÉCHAMENTS` (badge du nombre de transferts actifs), `BIBLIOTHÈQUE`, `PARAMÈTRES`, puis horloge, bloc compte et version. L’entrée active est marquée d’un fond clair et d’un filet lumineux ; transitions de pages animées.
- Pages : **Accueil, Téléchargements, Bibliothèque, Paramètres**. Aucune navigation inférieure.
- **Accueil** : « Bon retour » + recherche, bannière *À LA UNE* du jeu mis en avant (visuel, taille, niveau, `JOUER`/`INSTALLER`, `DÉTAILS`), section « Joués récemment » et grille « Jeux populaires ».
- **Bibliothèque** : trois compteurs (total, installés, non installés), recherche, filtres `TOUS LES JEUX` / `INSTALLÉS` / `NON INSTALLÉS`, tri (nom, taille, état) et cartes de tous les jeux du catalogue avec leur état réel et un bouton `JOUER` / `GÉRER` / `INSTALLER`.
- **Téléchargements** : quatre indicateurs (actifs, vitesse descendante, envoi, terminés), lignes de progression avec `PAUSE`, `VERIFIER`, `ANNONCER`, `DOSSIER`, `ANNULER`, file d’attente et historique des transferts terminés.
- **Paramètres** : sous-onglets `GÉNÉRAL`, `APPARENCE`, `TÉLÉCHARGEMENTS`, `À PROPOS DE SIRIUS` ; la modale **Compte SIRIUS** (pseudo local, e-mail, niveau, expiration, jeux installés, transferts en attente, `ENREGISTRER` / `FERMER`) s’ouvre depuis le bloc compte de la barre latérale.
- Cartes verticales arrondies avec animation de profondeur au survol ; surcouche de détail occupant ~85 % de la zone principale, avec expansion animée.
- Notifications animées : démarrage, fin, pause, erreur, espace disque insuffisant, vérification terminée.
- **Diagnostic réseau visible** : sous chaque téléchargement, l'état réel des trackers (combien répondent, première erreur), l'état du DHT dans les préférences et un bouton **Annoncer** pour forcer une annonce. Un transfert à 0 pair n'est plus une boîte noire.
- Illustrations vectorielles réelles (orbites, flèche de téléchargement, cartes vérifiées) dans les états vides : aucune image externe, aucun espace réservé.
- **Journal local** : chaque anomalie est écrite dans `%APPDATA%\SIRIUS\logs\sirius-AAAAAMMJJ.log` (et les erreurs de liaison WPF dans `binding-errors.log`). Une seule boîte de dialogue en cas d'erreur fatale, puis fermeture propre — plus de cascade de fenêtres.

### Moteur BitTorrent (MonoTorrent 3.0.2, embarqué)

- `InstallCommand` : téléchargement d'un `.torrent` fourni par le catalogue (embarqué ou en ligne) ou d'un fichier direct en HTTPS.
- Lecture des métadonnées (nom, taille, fichiers, trackers, infohash) avant tout téléchargement.
- Téléchargement réel des pièces, vérification SHA-1, reconstruction des fichiers, création des dossiers.
- Pause, reprise, annulation, vérification forcée des pièces, plusieurs téléchargements simultanés.
- Vitesses réelles (téléchargement/envoi), pairs connectés, sources, ETA et états : en file, connexion, téléchargement, pause, vérification, terminé, erreur.
- Reprise après redémarrage : les téléchargements incomplets sont réajoutés au moteur, l'état des pièces est vérifié.
- File d'attente réelle : le nombre de téléchargements simultanés configuré est respecté, les suivants passent en état « En file d'attente » puis démarrent dès qu'un emplacement se libère.
- Tableau de bord lié à l'état réel du moteur (aucune simulation de progression).

### Sirius Free / Premium

- `SpeedLimitService` : Sirius Free applique par défaut **60 %** du débit de référence utilisable (pourcentage configurable), réparti entre les téléchargements actifs.
- Sirius Premium supprimerait cette limitation artificielle ; les limites manuelles restent respectées.
- Application **à chaud** des limites (`TorrentManager.UpdateSettingsAsync`), sans interrompre les transferts.
- Les limites sont persistées dans `%APPDATA%\SIRIUS\settings.json`.
- **Aucun paiement, abonnement, compte en ligne ni statut Premium simulé** : le bouton Premium est une présentation, le plan reste Sirius Free.

### Données

Tout est stocké sous `%APPDATA%\SIRIUS` :

```
settings.json        préférences
downloads.json       téléchargements et reprise
library.json         contenus réellement terminés
catalog-links.json   associations catalogue ↔ torrent
recent.json          activité récente
cache/               cache MonoTorrent, fast-resume, DHT
torrents/            .torrent importés
```

Rien n'est écrit dans le dossier d'installation.

## 5. Catalogue de démonstration

Le catalogue livré contient une seule fiche, **Grand Theft Auto VI**, affichée à l'identique dans « À la une » et dans « Catalogue ». SIRIUS ne fournit **aucun média** : la fiche présente le visuel, la description et la destination, et le bouton **INSTALLER** exécute un téléchargement réel à partir de la source fournie par le catalogue.

Cette source vient de l'une des deux voies suivantes, jamais d'une saisie manuelle dans l'interface :

1. **catalogue embarqué** — une version compilée avec un `catalog.json` dans `Assets/Bundled` porte ses fiches, ses visuels et ses `.torrent` dans l'exécutable ;
2. **catalogue en ligne** — les fiches sont lues sur Supabase au démarrage, le `.torrent` est récupéré en HTTPS puis confié au moteur. Si une fiche fournit un fichier direct (`file_url`), le bouton devient **TÉLÉCHARGER** et le fichier est récupéré en HTTP, sans BitTorrent.

Une fiche sans source affiche « INSTALLER (source requise) » et explique où l'ajouter.

## 6. Légal

SIRIUS ne fournit aucun contenu. Utilisez uniquement des fichiers `.torrent` et des liens magnet dont la distribution est autorisée (logiciels libres, médias sous licence libre, données publiques). Un fichier `.torrent` ne contient que des métadonnées : les données sont récupérées auprès des pairs du réseau BitTorrent.

MonoTorrent est distribué sous licence MIT (© Alan McGovern et contributeurs). Les visuels du catalogue et l'icône appartiennent au projet.

## 7. Tests

`tests/Sirius.Tests` couvre :

- formatage des tailles, vitesses et ETA ;
- normalisation et persistance des préférences ;
- robustesse du stockage JSON (fichier corrompu) ;
- absence de bridage : `SpeedLimitService` renvoie toujours zéro limite ;
- lecture réelle des métadonnées d'un `.torrent` construit pour le test ;
- lecture du catalogue et des fiches (niveau d'abonnement requis).

Les tests sont exécutés par `BUILD.ps1` avant la publication. Les tests d'interface, le téléchargement d'un torrent légal et la vérification des pièces nécessitent une exécution manuelle sur Windows.

## Administration

`SiriusAdmin.exe` gère le catalogue publié sur Supabase : clé `service_role`, chargement du
catalogue en ligne, création/modification (fichiers envoyés sur le serveur) et
**suppression** qui retire la fiche de `public.catalogue`, purge son dossier du bucket et
la fait disparaître du client au démarrage suivant.
