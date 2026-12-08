using System.IO;
using System.Threading;
using Sirius.App.Configuration;
using Sirius.Core.Configuration;
using Sirius.Core.Models;
using Sirius.Core.Services;
using Sirius.Core.Storage;
using Sirius.Torrenting;

namespace Sirius.App.Services;

/// <summary>
/// Composition root de l'application. Construit les services et exécute la
/// séquence d'initialisation réelle.
/// </summary>
public sealed class AppServices : IAsyncDisposable
{
    public SettingsService Settings { get; }
    public CatalogService Catalog { get; }
    public LibraryService Library { get; }
    public DownloadsRepository Downloads { get; }
    public CatalogLinkService CatalogLinks { get; }
    public RecentService Recent { get; }
    public StorageService Storage { get; }
    public AccountService Account { get; }
    public TorrentEngine Engine { get; }
    public SpeedLimitService SpeedLimit { get; }
    public NotificationHub Notifications { get; }
    public DownloadCoordinator Coordinator { get; }
    public ContentVault Vault { get; }
    public SubscriptionService Subscription { get; }
    public UpdateService Update { get; }

    private AppServices()
    {
        AppPaths.EnsureCreated();

        Settings = new SettingsService();

        // Le catalogue est construit après les liens : les fiches embarquées par
        // SIRIUS Admin amènent leur propre fichier .torrent déjà associé.
        CatalogLinks = new CatalogLinkService();
        Catalog = new CatalogService(BundledCatalog.TryLoad(CatalogLinks));

        Library = new LibraryService();
        Downloads = new DownloadsRepository();
        Recent = new RecentService();
        Storage = new StorageService();
        Account = new AccountService();
        Engine = new TorrentEngine();
        SpeedLimit = new SpeedLimitService(Settings, Account, new NetworkReferenceBandwidthProvider());
        Notifications = new NotificationHub();
        Coordinator = new DownloadCoordinator(Engine, Downloads, Library, Settings, Storage, Notifications);
        Vault = new ContentVault();
        Subscription = new SubscriptionService(Settings);
        Update = new UpdateService();

        // Le visuel de la fiche suit le contenu installé : la bibliothèque
        // affiche l'image du jeu, pas seulement ses initiales.
        Coordinator.CoverResolver = id => string.IsNullOrWhiteSpace(id)
            ? null
            : Catalog.Get(id!)?.CoverPath;

        // Le niveau d'abonnement suit l'installation : la bibliothèque garde le
        // verrou même si la fiche est retirée du catalogue plus tard.
        Coordinator.TierResolver = id => string.IsNullOrWhiteSpace(id)
            ? 0
            : Catalog.Get(id!)?.RequiredTier ?? 0;

        // Chaque contenu terminé est verrouillé : l'Explorateur ne pourra pas
        // lancer le programme, seul SIRIUS le fera (et seulement avec un
        // abonnement en cours de validité).
        Coordinator.DownloadCompleted += (_, snapshot) =>
        {
            if (!Settings.Current.ProtegerExecutables)
                return;

            if (Directory.Exists(snapshot.SavePath))
                Vault.ProtectFolder(snapshot.SavePath);
        };
    }

    public static AppServices Create() => new();

    public async Task InitializeAsync(IProgress<StartupProgress> progress, CancellationToken cancellationToken = default)
    {
        // 1. Configuration : chemins AppData et préférences persistées.
        progress.Report(new StartupProgress { Step = "Configuration", Percent = 14 });
        AppLog.Write("configuration",
            $"dossier={Settings.Current.DownloadDirectory} ; simultanés={Settings.Current.MaxConcurrentDownloads} ; débit=maximal");
        Directory.CreateDirectory(Settings.Current.DownloadDirectory);
        AppPaths.EnsureCreated();
        await Task.Yield();

        // 2. Interface : vérification des ressources graphiques et du thème.
        progress.Report(new StartupProgress { Step = "Interface", Percent = 30 });
        EnsureAssetsAvailable();
        await Task.Yield();

        // 2 bis. Catalogue en ligne (Supabase) : la requête part maintenant et
        // se termine pendant l'initialisation du moteur, pour ne pas retarder
        // l'ouverture. En cas d'échec, le catalogue local reste en place.
        var remoteCatalog = RemoteCatalog.LoadAsync(Settings.Current, CatalogLinks, cancellationToken);

        // 3. Moteur BitTorrent embarqué.
        progress.Report(new StartupProgress { Step = "Moteur BitTorrent", Percent = 52 });
        await Engine.InitializeAsync().ConfigureAwait(true);
        SpeedLimit.Attach(Engine);
        await SpeedLimit.ApplyAsync().ConfigureAwait(true);

        if (await remoteCatalog.ConfigureAwait(true) is { } remote)
            Catalog.Replace(remote);

        // 4. Restauration des téléchargements interrompus.
        progress.Report(new StartupProgress { Step = "Restauration des téléchargements", Percent = 78 });
        await Coordinator.RestoreAsync().ConfigureAwait(true);

        cancellationToken.ThrowIfCancellationRequested();

        // 4 bis. Verrouillage des programmes déjà téléchargés.
        if (Settings.Current.ProtegerExecutables)
        {
            foreach (var entry in Library.GetAll())
            {
                if (Directory.Exists(entry.Location))
                    Vault.ProtectFolder(entry.Location);
            }
        }

        // 4 ter. Session : rafraîchissement et relecture de l'abonnement en
        // arrière-plan, pour que la page d'authentification ouvre sur un état juste.
        if (Subscription.IsSignedIn)
            _ = Subscription.VerifyAsync();

        // 4 quater. Mise à jour automatique : la vérification part en arrière-plan
        // et ne bloque jamais l'ouverture. Si un fichier est déjà prêt, il sera
        // installé à la fermeture (voir App.OnExit).
        _ = Update.DemarrerAsync();

        // 5. Accueil.
        progress.Report(new StartupProgress { Step = "Accueil", Percent = 100 });
        Directory.CreateDirectory(AppPaths.ImportedTorrentsDirectory);
    }

    /// <summary>
    /// Recharge le catalogue depuis le serveur et remplace la liste locale.
    /// Utilisé au démarrage, au retour sur la fenêtre et par le bouton
    /// « Rafraîchir » : une fiche ajoutée ou supprimée dans SIRIUSAdmin apparaît
    /// donc sans redémarrer le client.
    /// </summary>
    public async Task<(bool Ok, int Count, string Message)> RefreshCatalogAsync(
        CancellationToken cancellationToken = default)
    {
        var remote = await RemoteCatalog.LoadAsync(Settings.Current, CatalogLinks, cancellationToken)
            .ConfigureAwait(true);

        if (remote is null)
            return (false, 0, "Serveur injoignable — le catalogue affiché est conservé.");

        Catalog.Replace(remote);
        return (true, remote.Count, remote.Count == 0
            ? "Le catalogue en ligne est vide."
            : $"{remote.Count} fiche(s) à jour.");
    }

    private static void EnsureAssetsAvailable()
    {
        var assets = new[]
        {
            "pack://application:,,,/Assets/Covers/gta-vi.jpg"
        };

        foreach (var uri in assets)
        {
            _ = new Uri(uri, UriKind.Absolute);
        }
    }

    public async ValueTask DisposeAsync()
    {
        Vault.ProtectRunning();
        Coordinator.Dispose();
        await Engine.DisposeAsync().ConfigureAwait(false);
    }
}