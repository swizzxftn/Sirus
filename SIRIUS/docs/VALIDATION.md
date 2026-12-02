# Validation — état réel

Ce document distingue strictement ce qui a été **exécuté** de ce qui **reste à exécuter**.
Aucun résultat de compilation, de test ou de publication n'est déclaré sans exécution réelle.

## 1. Environnement de préparation

| Élément | Valeur |
|---|---|
| Système | Linux (conteneur de l'agent) |
| SDK .NET | **absent** (`dotnet`, `csc`, `msbuild`, `mono` introuvables) |
| Accès NuGet | **non disponible** (seuls GitHub et quelques registres sont accessibles) |
| Conséquence | `dotnet restore/build/test/publish` et l'exécution WPF **n'ont pas pu être lancés** |

`FINAL/` ne contient donc que `.gitkeep`. L'exécutable doit être produit sur Windows avec `BUILD.bat`.

## 2. Vérifications réellement effectuées

### 2.1 Fichiers et structure

- 9 fichiers `.xaml`, les 4 `.csproj` et `app.manifest` : **bien formés** (analyse XML).
- Solution `SIRIUS.sln` : 4 projets (`Sirius.Core`, `Sirius.Torrent`, `Sirius.App`, `Sirius.Tests`).
- Arborescence demandée présente : `src/`, `tests/`, `FINAL/`, `BUILD.bat`, `BUILD.ps1`, `README.md`.
- Modules présents : `Views`, `ViewModels`, `Models`, `Services`, `Torrent` (projet dédié), `Animations`, `Assets`, `Resources`, `Configuration`, `Storage`.

### 2.2 Cohérence XAML

- Toutes les clés `StaticResource` utilisées sont définies (thème, animations ou ressources locales) — 0 manquante.
- Tous les `x:Name` référencés depuis les code-behind existent dans le XAML correspondant.
- Aucune ressource `{StaticResource ...}` orpheline, aucun doublon de clé.

### 2.3 API MonoTorrent (version épinglée 3.0.2)

Source officielle récupérée depuis GitHub, **tag `release-v3.0.2`**, `version.txt` = `3.0.2`.
Les membres utilisés ont été vérifiés dans ce code source :

| Membre | Usage |
|---|---|
| `new ClientEngine(EngineSettings)` | démarrage du moteur |
| `ClientEngine.AddAsync(string, string, TorrentSettings)` / `AddAsync(MagnetLink, …)` | ajout de torrent / magnet |
| `ClientEngine.RemoveAsync(TorrentManager, RemoveMode)` | annulation |
| `ClientEngine.UpdateSettingsAsync(EngineSettings)` | limites de débit à chaud |
| `ClientEngine.TotalDownloadRate` / `TotalUploadRate` | vitesses réelles |
| `ClientEngine.StopAllAsync(TimeSpan)` | arrêt propre |
| `Torrent.LoadAsync(string)`, `Torrent.Name/Size/Files/AnnounceUrls/InfoHashes/IsPrivate` | lecture des métadonnées |
| `TorrentManager.StartAsync/PauseAsync/StopAsync/HashCheckAsync` | cycle de vie et vérification des pièces |
| `TorrentManager.Progress/State/Monitor/Peers/OpenConnections/Error/InfoHashes/SavePath` | états, vitesses, pairs, erreurs |
| `EngineSettingsBuilder(EngineSettings)`, `TorrentSettingsBuilder` | construction des réglages |
| `RemoveMode`, `TorrentState`, `InfoHash.ToHex()` | états et empreintes |

Correction appliquée après vérification : `ClientEngine.PeerListeners` est **internal** en 3.0.2 ; l'application n'y fait pas appel et déduit le port des réglages d'écoute.

### 2.4 Ressources graphiques

- 6 visuels de catalogue locaux (JPEG 520×760, ~460 Ko au total), générés pour le projet, sans texte ni marque.
- `Assets/Sirius.ico` : icône multi-résolutions (16, 32, 48, 64, 128, 256 px), contrôlée visuellement.
- Emblème : géométrie 3D procédurale (`MeshGeometry3D` — étoile biseautée, tore orbital, sphère), aucune image de logo externe.

### 2.5 Analyse syntaxique du code C#

- Analyse de **43 fichiers C#** avec la grammaire `tree-sitter-c-sharp` (WASM) : **0 erreur de syntaxe, 0 nœud manquant**.
- Équilibrage des accolades/parenthèses/crochets vérifié en complément.
- Aucun `TODO`, `FIXME` ni `NotImplementedException`.
- Aucun appel à qBittorrent ou à un client externe.

> Cette analyse valide la **syntaxe** uniquement. Elle ne remplace pas la compilation Roslyn :
> les erreurs de types, de surcharge ou de résolution de membres ne sont détectées qu'à la compilation.

### 2.6 Cohérence des liaisons MVVM

- Extraction de tous les `{Binding …}` des vues et confrontation aux propriétés publiques des ViewModels correspondants :
  toutes les liaisons de premier niveau sont résolues (`HomeViewModel`, `CatalogItemViewModel`, `DownloadsViewModel`,
  `DownloadRowViewModel`, `LibraryViewModel`, `LibraryRowViewModel`, `AccountViewModel`, `SettingsViewModel`,
  `AboutViewModel`, `DetailViewModel`, `MainViewModel`, `MenuEntry`, `ActivityRow`).

## 3. Vérifications NON exécutées (à faire sur Windows)

Ces points **ne sont pas validés** à ce stade :

1. `dotnet restore` (MonoTorrent 3.0.2, xunit).
2. Compilation Release de la solution.
3. Exécution des tests `Sirius.Tests`.
4. Lancement de l'application (`StartupWindow`, `MainWindow`).
5. Rendu du logo 3D et de son entrée horizontale droite → gauche.
6. Menu hamburger, tiroir, transitions, surcouche de détail, notifications.
7. Téléchargement réel d'un `.torrent` légal, vérification des pièces, création des dossiers.
8. Limitation de débit à chaud (Sirius Free 60 %) observée sur le trafic réel.
8 bis. Respect de la limite de téléchargements simultanés et promotion de la file d'attente.
9. Publication self-contained et vérification de `FINAL/Sirius.exe`.

## 4. Commandes de validation sur Windows

```powershell
cd SIRIUS
dotnet --list-sdks
dotnet restore SIRIUS.sln
dotnet build SIRIUS.sln -c Release
dotnet test tests\Sirius.Tests\Sirius.Tests.csproj -c Release
powershell -ExecutionPolicy Bypass -File .\BUILD.ps1
Get-ChildItem .\FINAL
```

Attendu : `FINAL/Sirius.exe` seul, exécutable sans runtime .NET installé.

## 5. Points de contrôle manuels après publication

- Entrée du logo : déplacement horizontal de la droite vers la gauche, rotation 3D, décélération, stabilisation, puis mouvement résiduel.
- Progression de démarrage alignée sur les étapes réelles, sans attente artificielle.
- `INSTALLER` inactif sur une carte de démonstration, actif après association d'un `.torrent` autorisé.
- Pause/reprise/annulation/vérification, ouverture du dossier.
- Bibliothèque persistante après redémarrage.
- Limite Free appliquée au moteur ; passage manuel à 0 Ko/s = limite Sirius Free.
