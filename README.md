# VIop — SIRIUS

> Client BitTorrent Windows, WPF/XAML, moteur MonoTorrent embarqué.
> Cette page reprend la documentation du projet ; le code vit dans [`SIRIUS/`](SIRIUS).

## SIRIUS

> **Your downloads. Your universe.**

Application de bureau **native Windows 10/11 x64** : WPF, XAML, MVVM, .NET 8 et moteur BitTorrent **MonoTorrent** embarqué dans le processus. Ce n'est ni une maquette, ni une page web encapsulée : l'interface est du XAML WPF compilé, l'emblème est une géométrie 3D réelle et les téléchargements sont exécutés par un vrai moteur BitTorrent.

---

### 1. Exigences

| Élément | Version |
|---|---|
| Windows | 10 (1809+) ou 11, x64 |
| SDK .NET | 8.0 (ou supérieur, pour compiler) |
| Runtime .NET | **aucun** pour l'exécutable publié (self-contained) |

L'exécutable produit par `BUILD.ps1` dans `FINAL/` est autonome : il embarque le runtime .NET, WPF, MonoTorrent et les ressources graphiques. Aucun client BitTorrent externe (qBittorrent, Transmission…) n'est nécessaire.

> **État vérifié** : la solution a été compilée et testée sur un runner **Windows** (GitHub Actions, SDK .NET 8) — compilation Release, tests xunit et publication self-contained single-file réussies. `Sirius.exe` (64 Mo) et `SiriusAdmin.exe` (68 Mo), `Sirius-win-x64.zip` (application + notice) et `SHA256SUMS.txt` sont téléchargeables depuis la release [`sirius-v1.0.0`](https://github.com/swizzxftn/VIop/releases/tag/sirius-v1.0.0). En local, `BUILD.bat` régénère `FINAL/Sirius.exe` (le binaire n'est pas versionné dans Git).

### 1 bis. SIRIUS Admin — composer sa propre version client

`Sirius.Admin` est une seconde application (WPF, `src/Sirius.Admin`) qui sert d'atelier :

1. vérifiez la présence du SDK .NET (l'atelier le détecte) ;
2. ajoutez une ou plusieurs fiches (titre, catégorie, description) ;
3. choisissez pour chacune un **fichier `.torrent`** et un **visuel** ;
4. cliquez sur **Compiler la version client**.

**Les sources du client sont embarquées dans `SiriusAdmin.exe`** : aucun dépôt à cloner, il suffit du SDK .NET 8+ sur la machine. L'atelier les extrait dans un dossier temporaire, y écrit `src/Sirius.App/Assets/Bundled/` (manifeste `catalog.json`, visuels, `.torrent`), puis lance `dotnet publish` : le résultat est un **`Sirius.exe` unique** dans lequel ces fichiers sont embarqués en ressources WPF. Au démarrage, le client lit le manifeste, recopie le `.torrent` dans `%APPDATA%\SIRIUS\torrents` et associe la source : le bouton **INSTALLER** de la fiche lance directement un téléchargement réel.

Sans exécutable produit par l'atelier, le client conserve son catalogue par défaut (une fiche unique). Prérequis : SDK .NET 8 ou supérieur ; si vous avez cloné le dépôt, le champ « Sources » permet d'utiliser votre copie locale à la place des sources embarquées. `SiriusAdmin.exe` est publié avec la release.

### 1 ter. Catalogue hébergé sur Supabase

Le catalogue peut aussi vivre **en ligne** : l'application interroge votre projet Supabase au démarrage, télécharge les visuels et les `.torrent` à la demande, puis les associe exactement comme un catalogue embarqué. Sans réseau, le catalogue local reste actif.

1. Créez un projet sur [supabase.com](https://supabase.com).
2. **SQL Editor → New query** : collez [`supabase/schema.sql`](SIRIUS/supabase/schema.sql) et exécutez-le. Il crée la table `public.catalogue`, le bucket public `sirius` et les politiques de lecture pour la clé `anon`.
3. **Storage → sirius** : déposez vos visuels et vos fichiers `.torrent`. Chaque fichier obtient une URL publique de la forme `https://<projet>.supabase.co/storage/v1/object/public/sirius/<fichier>`.
4. **Table editor → catalogue** : ajoutez une ligne par fiche — `id`, `title`, `category`, `description`, `cover_url`, `torrent_url`, `size_bytes`, `featured`.
5. Dans SIRIUS, **rien à configurer** : l'URL et la clé publique `anon` sont compilées dans l'application et le catalogue se charge au démarrage. Cette configuration n'est **pas exposée dans l'interface** ; pour la changer, modifiez `remoteCatalogUrl` / `remoteCatalogKey` dans `%APPDATA%\SIRIUS\settings.json`.

Le projet est **préconfiguré** : l'URL et la clé publique `anon` sont compilées dans `Sirius.exe` **et** dans `SiriusAdmin.exe`, et le catalogue en ligne est actif par défaut. Vous pouvez les remplacer dans Paramètres ou dans l'atelier.

**Publier depuis l'atelier** : `SiriusAdmin.exe` → bouton **Publier sur Supabase**. Les visuels et les `.torrent` partent dans le bucket `sirius`, les fiches dans la table `catalogue` (upsert sur `id`). Le client affiche les changements au démarrage suivant, sans recompilation. L'écriture demande une clé autorisée : la clé **`service_role`** saisie dans l'atelier (elle reste sur votre poste, jamais dans l'exe). Avec la clé publique `anon`, Supabase répond `new row violates row-level security policy` — c'est normal : décommentez alors le bloc « écriture » de [`supabase/schema.sql`](SIRIUS/supabase/schema.sql) si vous acceptez que la clé publique puisse écrire. L'atelier affiche le rôle détecté dans la clé avant d'envoyer quoi que ce soit, et vérifie que le bucket `sirius` existe. Si votre table date d'avant l'ajout des colonnes `file_url` / `file_size_bytes`, l'atelier ignore ces colonnes à la publication (il le signale dans le journal) — ou exécutez `alter table public.catalogue add column if not exists file_url text, add column if not exists file_size_bytes bigint;` puis `notify pgrst, 'reload schema';`.

**Flux par défaut (recommandé)** : une fiche n'a besoin que d'un **`.torrent`**. À la publication, il part dans le bucket `sirius`, la ligne `catalogue` reçoit `torrent_url`, et le client le récupère en HTTPS au démarrage avant de confier le téléchargement au moteur embarqué. Si la récupération échoue (réseau coupé), elle est retentée au moment où l'utilisateur clique sur INSTALLER.

**Téléchargement direct (facultatif, sans torrent)** : le champ « Fichier à héberger » accepte n'importe quel fichier. À la publication, il part dans le bucket `sirius` et la fiche reçoit une URL `file_url`. Le client la voit dans le catalogue, affiche **TÉLÉCHARGER** et récupère le fichier en HTTPS — aucun pair, aucun tracker, aucun `.torrent` : c'est un téléchargement HTTP ordinaire, avec avancement, pause, reprise et reprise du fichier dans le dossier de destination.

Précisions utiles :

- la clé `anon` est **publique par conception** ; ce sont les politiques RLS du fichier SQL qui limitent la lecture (aucune écriture depuis l'application) ;
- le format accepté est celui d'une table Supabase **ou** d'un simple fichier `catalog.json` servi en HTTPS (même structure que celui produit par SIRIUS Admin) — dans ce cas, la clé n'est pas nécessaire ;
- `size_bytes` est facultatif : il sert à afficher la taille avant le téléchargement.

### 1 quater. Débit maximal

**Paramètres → Téléchargements → Débit maximal (sans limite)** supprime la limite Sirius Free et le plafond d'envoi, et pousse le moteur à 500 connexions (250 par torrent), 60 connexions semi-ouvertes, 16 slots d'envoi et 64 Mo de cache disque.

Au-delà de ces réglages, la vitesse dépend de trois choses hors de l'application : le nombre de sources réellement connectables sur le torrent, la redirection du port d'écoute sur le routeur (UPnP activé = plus de pairs entrants, donc plus vite) et votre ligne. Le mode débit maximal ne crée pas de sources.

### 2. Construire l'exécutable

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

### 3. Structure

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

### 4. Fonctionnalités

#### Interface

- Fenêtre **1150 × 760**, minimum **950 × 650**, centrée, redimensionnable, barre de titre personnalisée, coins arrondis, ombre.
- Thème noir profond avec halo froid, grille technique discrète et filet lumineux sous la barre titre.
- **Boutons transparents à contour blanc**, halo bleu froid au survol, libellés toujours lisibles (aucun aplat blanc).
- Typographie **premium embarquée** : *Sora* (Bold / SemiBold) pour la marque et les titres, *Manrope* (Regular / Medium / Bold) pour le texte d'interface — licence SIL OFL 1.1, aucune installation requise sur la machine cible.
- **Logo 3D réel** : étoile à huit branches biseautée, anneau orbital et cœur stellaire générés en `MeshGeometry3D`, matière chromée (diffuse + spéculaire + émissive), éclairage directionnel animé.
- Entrée du logo **horizontale de droite à gauche** avec rotation 3D (`Rotation3DY` 82° → 0°), décélération (Quartic/Quintic ease-out) et stabilisation (micro-oscillation puis repos), puis mouvement résiduel et reflets évolutifs.
- Séquence de démarrage réelle : fond noir, entrée du logo, titre, slogan, progression et libellés d'étapes correspondant à l'initialisation effective (configuration, interface, moteur, restauration, accueil). Aucun délai artificiel : l'attente correspond à la fin réelle de l'animation d'entrée.
- Menu hamburger animé (transformation en croix), tiroir latéral, zone extérieure assombrie, apparition échelonnée des entrées, fermeture au clic extérieur ou par `Échap`, transitions de pages animées.
- Pages : **Accueil, Téléchargements, Bibliothèque, Compte, Paramètres, À propos**. Aucune navigation inférieure.
- Cartes verticales arrondies avec animation de profondeur au survol ; surcouche de détail occupant ~85 % de la zone principale, avec expansion animée.
- Notifications animées : démarrage, fin, pause, erreur, espace disque insuffisant, vérification terminée.
- **Diagnostic réseau visible** : sous chaque téléchargement, l'état réel des trackers (combien répondent, première erreur), l'état du DHT dans les préférences et un bouton **Annoncer** pour forcer une annonce. Un transfert à 0 pair n'est plus une boîte noire.
- Illustrations vectorielles réelles (orbites, flèche de téléchargement, cartes vérifiées) dans les états vides : aucune image externe, aucun espace réservé.
- **Journal local** : chaque anomalie est écrite dans `%APPDATA%\SIRIUS\logs\sirius-AAAAAMMJJ.log` (et les erreurs de liaison WPF dans `binding-errors.log`). Une seule boîte de dialogue en cas d'erreur fatale, puis fermeture propre — plus de cascade de fenêtres.

#### Moteur BitTorrent (MonoTorrent 3.0.2, embarqué)

- `InstallCommand` : téléchargement d'un `.torrent` fourni par le catalogue (embarqué ou en ligne) ou d'un fichier direct en HTTPS.
- Lecture des métadonnées (nom, taille, fichiers, trackers, infohash) avant tout téléchargement.
- Téléchargement réel des pièces, vérification SHA-1, reconstruction des fichiers, création des dossiers.
- Pause, reprise, annulation, vérification forcée des pièces, plusieurs téléchargements simultanés.
- Vitesses réelles (téléchargement/envoi), pairs connectés, sources, ETA et états : en file, connexion, téléchargement, pause, vérification, terminé, erreur.
- Reprise après redémarrage : les téléchargements incomplets sont réajoutés au moteur, l'état des pièces est vérifié.
- File d'attente réelle : le nombre de téléchargements simultanés configuré est respecté, les suivants passent en état « En file d'attente » puis démarrent dès qu'un emplacement se libère.
- Tableau de bord lié à l'état réel du moteur (aucune simulation de progression).

#### Sirius Free / Premium

- `SpeedLimitService` : Sirius Free applique par défaut **60 %** du débit de référence utilisable (pourcentage configurable), réparti entre les téléchargements actifs.
- Sirius Premium supprimerait cette limitation artificielle ; les limites manuelles restent respectées.
- Application **à chaud** des limites (`TorrentManager.UpdateSettingsAsync`), sans interrompre les transferts.
- Les limites sont persistées dans `%APPDATA%\SIRIUS\settings.json`.
- **Aucun paiement, abonnement, compte en ligne ni statut Premium simulé** : le bouton Premium est une présentation, le plan reste Sirius Free.

#### Données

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

### 5. Catalogue de démonstration

Le catalogue livré contient une seule fiche, **Grand Theft Auto VI**, affichée à l'identique dans « À la une » et dans « Catalogue ». SIRIUS ne fournit **aucun média** : la fiche présente le visuel, la description et la destination, et le bouton **INSTALLER** exécute un téléchargement réel à partir de la source fournie par le catalogue.

Cette source vient de l'une des deux voies suivantes, jamais d'une saisie manuelle dans l'interface :

1. **catalogue embarqué** — une version compilée avec SIRIUS Admin porte ses fiches, ses visuels et ses `.torrent` dans l'exécutable ;
2. **catalogue en ligne** — les fiches sont lues sur Supabase au démarrage, le `.torrent` est récupéré en HTTPS puis confié au moteur. Si une fiche fournit un fichier direct (`file_url`), le bouton devient **TÉLÉCHARGER** et le fichier est récupéré en HTTP, sans BitTorrent.

Une fiche sans source affiche « INSTALLER (source requise) » et explique où l'ajouter.

### 6. Légal

SIRIUS ne fournit aucun contenu. Utilisez uniquement des fichiers `.torrent` et des liens magnet dont la distribution est autorisée (logiciels libres, médias sous licence libre, données publiques). Un fichier `.torrent` ne contient que des métadonnées : les données sont récupérées auprès des pairs du réseau BitTorrent.

MonoTorrent est distribué sous licence MIT (© Alan McGovern et contributeurs). Les visuels du catalogue et l'icône sont des créations locales générées pour ce projet.

### 7. Tests

`tests/Sirius.Tests` couvre :

- formatage des tailles, vitesses et ETA ;
- normalisation et persistance des préférences ;
- robustesse du stockage JSON (fichier corrompu) ;
- calcul et application de la limite Sirius Free (60 %), priorité des limites manuelles ;
- absence de statut Premium / d'authentification ;
- lecture réelle des métadonnées d'un `.torrent` construit pour le test ;
- nature strictement démonstrative du catalogue.

Les tests sont exécutés par `BUILD.ps1` avant la publication. Les tests d'interface, le téléchargement d'un torrent légal et la vérification des pièces nécessitent une exécution manuelle sur Windows.
