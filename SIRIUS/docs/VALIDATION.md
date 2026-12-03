# Validation — état réel

Ce document distingue strictement ce qui a été **exécuté** de ce qui **reste à exécuter**.
Aucun résultat n'est déclaré sans exécution réelle.

## 1. Environnements

| Environnement | Usage | SDK .NET |
|---|---|---|
| Conteneur de l'agent (Linux) | écriture du code, analyse statique | **absent** (pas de compilation possible) |
| GitHub Actions `windows-latest` | compilation, tests, publication | **.NET 8.0.x** |

Le code n'a donc pas été compilé dans le conteneur Linux, mais il l'a été **réellement sur Windows**
via le workflow `.github/workflows/windows-build.yml`.

## 2. Validations Windows exécutées (GitHub Actions)

Runs `46893644481`, `46894062638`, `46897092823` (polices + correction des libellés) et `46897520884` (titres à retour à la ligne + filet lumineux) — job `build` en 1 min 44 s à 1 min 55 s :

| Étape | Résultat |
|---|---|
| `dotnet restore SIRIUS.sln` | ✅ |
| `dotnet build SIRIUS.sln -c Release` | ✅ (Core, Torrent, App WPF + XAML, Tests) |
| `dotnet test` (xunit) | ✅ tous les tests passent |
| `dotnet publish -r win-x64 --self-contained -p:PublishSingleFile=true` | ✅ |
| Vérification `Sirius.exe` présent | ✅ |
| Upload artefact `Sirius-win-x64` | ✅ |
| Publication de l'asset de release | ✅ `Sirius.exe` — 68 294 890 octets (65,1 Mo) |

Téléchargement : <https://github.com/swizzxftn/SiriuS/releases/tag/sirius-v1.0.0>

### 2.5 Atelier SIRIUS Admin et nettoyage de l'interface

| Élément | Mise en œuvre |
|---|---|
| Nouveau projet `Sirius.Admin` (WPF, net8.0-windows) | Atelier : liste de fiches, champs titre/catégorie/description, sélecteurs `.torrent` et visuel, choix de la sortie, journal en direct. |
| Fichiers embarqués dans l'exécutable | L'atelier écrit `src/Sirius.App/Assets/Bundled/` (manifeste + fichiers) puis publie le client en single-file ; les ressources sont incluses via `<Resource Include="Assets\Bundled\**\*" />`. |
| Atelier autonome | Les sources des projets `Sirius.App`, `Sirius.Core` et `Sirius.Torrent` sont embarquées dans `SiriusAdmin.exe` (`EmbeddedResource` avec `LogicalName` `sirius-src/…`) ; sans dépôt local, l'atelier les extrait, compile, puis nettoie le dossier temporaire. |
| Icônes d'interface | Glyphes système Windows (`Segoe Fluent Icons`, repli `Segoe MDL2 Assets`) : maison pour l'accueil, flèche pour les téléchargements, bibliothèque, contact, engrenage, info. Aucun fichier d'icône supplémentaire embarqué. |
| Démarrage | Animation d'entrée ramenée de 1,9 s à ~1,05 s (logo) et filet de sécurité de 2,5 s : la fenêtre principale s'ouvre plus vite, sans changer le poids du paquet. |
| Catalogue en ligne | `RemoteCatalog` interroge Supabase (`/rest/v1/catalogue`) ou un `catalog.json` HTTPS, télécharge visuels et `.torrent`, puis `CatalogService.Replace` remplace les fiches ; en cas d'échec la requête est journalisée et le catalogue local reste en place. Paramétrable et synchronisable depuis **Paramètres**. |
| Cloud préconfiguré | `SiriusCloud` (Core) porte l'URL et la clé `anon` du projet : valeurs par défaut d'`AppSettings` (client) et de l'atelier, avec migration unique `CloudDefaultsApplied` pour les réglages existants. |
| Aucune configuration visible | La section « Catalogue en ligne » a été retirée de la page Paramètres : le client se contente des valeurs compilées (`SiriusCloud`) et charge le catalogue au démarrage. Aucune URL ni clé n'est affichée à l'utilisateur. |
| Publication depuis l'atelier | `SupabasePublisher` envoie visuels et `.torrent` dans `storage/v1/object/sirius/…` puis fait un upsert REST sur `public.catalogue` ; bouton **Publier sur Supabase**. |
| Téléchargement direct | `DirectDownloader` récupère un fichier HTTPS par flux, avec débit, pause/reprise et `.part` ; `DownloadCoordinator.StartDirectAsync` réutilise la liste des téléchargements et la bibliothèque. Colonne `file_url` du catalogue. |
| Flux .torrent seul | L'atelier publie le `.torrent`, le client le récupère en HTTPS puis le moteur BitTorrent télécharge le contenu ; `RemoteCatalog.EnsureTorrentAsync` refait la récupération au clic sur INSTALLER si elle a échoué au démarrage. |
| Diagnostic de publication | `SupabasePublisher.InspectRole` décode le rôle du JWT (`anon` / `service_role`), `EnsureBucketAsync` vérifie le bucket et les erreurs RLS sont traduites en consigne actionnable. Fenêtre de l'atelier élargie à 1040 px, colonne de fiches réduite, barres de défilement horizontales désactivées. |
| Débit | `SpeedLimitService` renvoie toujours 0 (illimité) : aucune limite, aucun pourcentage, aucun plafond d'envoi. Moteur à 500 connexions (60 semi-ouvertes), 250 par torrent, 16 slots d'envoi, 64 Mo de cache. |
| Authentification | Page plein écran (`MainViewModel.Auth`) affichée quand `SubscriptionService.IsSignedIn` est faux : le catalogue est invisible avant connexion. |
| Rôles des écrans | Accueil = installer (fiche → installation, filtrée par niveau) ; Bibliothèque = cartes identiques, LANCER uniquement + DÉSINSTALLER avec `ConfirmDialog`, puis suppression réelle du dossier. |
| Abonnement à niveaux | `abonnements.niveau` (1–3) + `catalogue.niveau` : `SubscriptionService.CanLaunch` compare le niveau de la fiche à celui de l'abonnement ; inscription via `/auth/v1/signup`, liens de paiement lus dans `public.liens_paiement`. |
| Lancement verrouillé | `ContentVault` pose un refus d'exécution ACL sur chaque `.exe` téléchargé ; Bibliothèque → LANCER lève le droit, démarre le programme et le rétablit à la fermeture. |
| Import de fichier dans l'atelier | Champ « Fichier à distribuer » : le fichier est envoyé dans le bucket `sirius` à la publication, sa taille et son URL sont écrites dans la ligne `catalogue`. |
| Association manuelle retirée | Le bouton « Associer un .torrent » disparaît de la fiche : les sources viennent du catalogue embarqué ou en ligne, et la fiche explique l'état de la source. |
| Lecture côté client | `BundledCatalog.TryLoad` lit `Assets/Bundled/catalog.json` via `Application.GetResourceStream`, extrait le `.torrent` dans `%APPDATA%\SIRIUS\torrents` et l'associe à la fiche (INSTALLER fonctionne sans manipulation). |
| Badge `DÉMO` | Supprimé de la carte et de la fiche ; libellés « Démonstration — aucune source » remplacés par « Aucune source associée ». |
| Indicateurs de débit | Nouveau style `FlatPill` (sans contour, même rayon et même fond que les boutons voisins), appliqué au débit des téléchargements et au statut du moteur. |
| Vérification | `dotnet build SIRIUS.sln` compile désormais aussi `Sirius.Admin` ; un test xunit vérifie qu'un catalogue embarqué remplace bien le catalogue par défaut. |

### 2.4 Évolutions de présentation (3e retour utilisateur)

- Bouton « Importer un .torrent » retiré de l'accueil, de l'en-tête des téléchargements et de l'état vide : le parcours passe désormais par la fiche du catalogue (Associer puis INSTALLER).
- Catalogue réduit à une seule fiche, « Grand Theft Auto VI », réutilisée telle quelle dans « À la une » et « Catalogue ».
- Visuel de la fiche : **key art officiel fourni par l'utilisateur** (`Assets/Covers/gta-vi.jpg`, 520 × 924, redimensionné depuis l'original 1080 × 1920, aucune image générée). Ce visuel est la propriété de Rockstar Games : il n'est pas couvert par la licence du projet et doit être remplacé avant toute diffusion publique.
- Typographie remplacée : **Sora** (titres, marque) et **Manrope** (interface) remplacent les polices précédentes ; fichiers statiques instanciés depuis les sources variables Google Fonts, licences OFL conservées.

### 2.3 Bugs constatés en exécution (2e capture) et corrigés

| Symptôme observé | Cause réelle | Correction |
|---|---|---|
| « A hashcheck can only be performed when the manager is stopped. State: Paused » au clic sur **Vérifier** | `TorrentManager.HashCheckAsync` exige l'état **Stopped** (`Mode.CanHashCheck`) : `PauseAsync` place le gestionnaire en `Paused`, donc le hachage était refusé. | `VerifyAsync` appelle désormais `StopAsync` puis `HashCheckAsync(autoStart)`. |
| Ligne bloquée en « Erreur » après un échec transitoire | `MapState` traitait `item.ErrorMessage` comme un état d'erreur permanent ; seul `ResumeAsync` l'effaçait. | Auto-guérison : le message est effacé dès que le gestionnaire atteint un état sain (Starting/Metadata/Downloading/Seeding/Hashing). |
| Téléchargement à 0 pair / 0 source, sans explication | Aucune donnée sur les trackers n'était exposée : impossible de distinguer « torrent sans seeders », « tracker injoignable » ou « DHT muet ». | Nouveau diagnostic : résumé des trackers (total, répondants, première erreur) sous chaque ligne, état DHT dans Paramètres, bouton **Annoncer** (annonce forcée) et journal moteur dans `%APPDATA%\SIRIUS\logs`. |
| Notification « Vérification des pièces » affichée après coup | L'annonce était émise après l'attente du hachage, qui dure plusieurs minutes sur un gros torrent. | Notification émise avant le hachage. |

### 2.2 Bugs constatés en exécution (capture utilisateur) et corrigés

| Symptôme observé | Cause réelle | Correction |
|---|---|---|
| Cascade de fenêtres « Une liaison TwoWay ou OneWayToSource ne peut pas fonctionner sur la propriété en lecture seule Progress » | `ProgressBar.Value` est lié en **TwoWay par défaut** (`RangeBase.Value` porte `BindsTwoWayByDefault`) alors que `DownloadRowViewModel.Progress` n'a qu'un setter privé. Chaque ligne de téléchargement instanciait le modèle et levait l'exception, une fois par passe de rendu. | Liaison passée en `Mode=OneWay` dans `DownloadsView.xaml`. |
| Les fenêtres d'erreur se répétaient indéfiniment | Le gestionnaire `DispatcherUnhandledException` affichait une boîte et rendait la main (`Handled = true`) sans arrêter l'application : l'exception se reproduisait à chaque rendu. | Une seule boîte, journalisation complète (pile incluse), puis `Shutdown(-1)`. |
| Risque de plantage depuis n'importe quel bouton | `RelayCommand.Execute` et `AsyncRelayCommand.Execute` laissaient remonter les exceptions au Dispatcher (import d'un `.torrent` corrompu, cache verrouillé, dossier inaccessible…). | Les commandes capturent l'exception, la journalisent et affichent une notification en français. |
| Risque d'exception inter-thread | Les événements du moteur (`Tick`, `DownloadCompleted`) arrivent sur des threads de fond et mettaient à jour des `ObservableCollection` liées à l'interface. | `DownloadCoordinator.Post` ramène systématiquement les notifications sur le `Dispatcher` (fallback `SynchronizationContext`). |
| Commandes de ligne recréées à chaque lecture | `PauseCommand => new AsyncRelayCommand(...)` dans un getter : nouvel objet à chaque liaison, abonnements inutiles. | Commandes mises en cache dans le constructeur de `DownloadRowViewModel`. |

### 2.1 Erreurs réelles détectées puis corrigées

1. `CS0246` — `ObservableObject` introuvable dans `AboutViewModel` : `using Sirius.Core.Common;` ajouté.
2. `CS8618` — `TorrentAssociation.DisplayName` non initialisé : initialisé à `string.Empty`.
3. `Dispatcher.Yield(DispatcherPriority)` appelé sur une instance alors que la méthode est statique : qualifié par le type.

### 2.2 Vérifications statiques complémentaires (conteneur Linux)

- 14 fichiers `.xaml`, 4 `.csproj` et `app.manifest` : XML valide.
- Toutes les clés `StaticResource` résolues ; tous les `x:Name` utilisés existent ; `x:Class` ↔ code-behind cohérents.
- 43 fichiers C# analysés avec `tree-sitter-c-sharp` : 0 erreur de syntaxe.
- Liaisons `{Binding}` de premier niveau confrontées aux ViewModels : toutes résolues.
- API MonoTorrent vérifiée contre le tag officiel `release-v3.0.2` (source GitHub).
- Ressources graphiques : 6 visuels 520×760 (~460 Ko), icône multi-résolutions contrôlée visuellement.

## 3. Couverture des tests exécutés

`tests/Sirius.Tests` (xunit) : formatage des tailles/vitesses/ETA, normalisation et persistance des préférences,
stockage JSON corrompu, calcul et application de la limite Sirius Free (60 %), priorité des limites manuelles,
absence de Premium/authentification, lecture réelle des métadonnées d'un `.torrent` construit pour le test,
nature strictement démonstrative du catalogue.

## 4. Vérifications NON exécutées

Ces points ne peuvent pas être validés par une CI headless et **ne sont pas déclarés comme validés** :

1. Lancement interactif de `Sirius.exe` et rendu de la fenêtre.
2. Rendu du logo 3D et de son entrée horizontale droite → gauche, puis mouvement résiduel.
3. Menu hamburger, tiroir, transitions de pages, surcouche de détail, notifications.
4. Téléchargement réel d'un `.torrent` légal, vérification des pièces, création des dossiers.
5. Limitation de débit à chaud observée sur le trafic réel (Sirius Free 60 %).
6. Respect de la limite de téléchargements simultanés et promotion de la file d'attente.
7. Exécution du binaire sur une machine Windows **sans runtime .NET installé**.

## 5. Reproduire la validation en local

```powershell
cd SIRIUS
dotnet --list-sdks
dotnet restore SIRIUS.sln
dotnet build SIRIUS.sln -c Release
dotnet test tests\Sirius.Tests\Sirius.Tests.csproj -c Release
powershell -ExecutionPolicy Bypass -File .\BUILD.ps1
Get-ChildItem .\FINAL
```

Attendu : `FINAL/Sirius.exe`, environ 65,1 Mo, sans DLL annexe.

## 6. Points de contrôle manuels après publication

- Entrée du logo : déplacement horizontal de la droite vers la gauche, rotation 3D, décélération, stabilisation.
- Progression de démarrage alignée sur les étapes réelles, sans attente artificielle.
- `INSTALLER` inactif sur une carte de démonstration, actif après association d'un `.torrent` autorisé.
- Pause/reprise/annulation/vérification, ouverture du dossier.
- Bibliothèque persistante après redémarrage.
- Limite Free appliquée au moteur ; limite manuelle à 0 = limite Sirius Free.
