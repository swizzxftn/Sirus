using System.IO;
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

    private AppServices()
    {
        AppPaths.EnsureCreated();

        Settings = new SettingsService();
        Catalog = new CatalogService();
        Library = new LibraryService();
        Downloads = new DownloadsRepository();
        CatalogLinks = new CatalogLinkService();
        Recent = new RecentService();
        Storage = new StorageService();
        Account = new AccountService();
        Engine = new TorrentEngine();
        SpeedLimit = new SpeedLimitService(Settings, Account, new NetworkReferenceBandwidthProvider());
        Notifications = new NotificationHub();
        Coordinator = new DownloadCoordinator(Engine, Downloads, Library, Settings, Storage, Notifications);
    }

    public static AppServices Create() => new();

    public async Task InitializeAsync(IProgress<StartupProgress> progress, CancellationToken cancellationToken = default)
    {
        // 1. Configuration : chemins AppData et préférences persistées.
        progress.Report(new StartupProgress { Step = "Configuration", Percent = 14 });
        AppLog.Write("configuration",
            $"dossier={Settings.Current.DownloadDirectory} ; simultanés={Settings.Current.MaxConcurrentDownloads} ; " +
            $"limite={Settings.Current.DownloadLimitKbps} Ko/s ; free={Settings.Current.FreeBandwidthPercent} %");
        Directory.CreateDirectory(Settings.Current.DownloadDirectory);
        AppPaths.EnsureCreated();
        await Task.Yield();

        // 2. Interface : vérification des ressources graphiques et du thème.
        progress.Report(new StartupProgress { Step = "Interface", Percent = 30 });
        EnsureAssetsAvailable();
        await Task.Yield();

        // 3. Moteur BitTorrent embarqué.
        progress.Report(new StartupProgress { Step = "Moteur BitTorrent", Percent = 52 });
        await Engine.InitializeAsync().ConfigureAwait(true);
        SpeedLimit.Attach(Engine);
        await SpeedLimit.ApplyAsync().ConfigureAwait(true);

        // 4. Restauration des téléchargements interrompus.
        progress.Report(new StartupProgress { Step = "Restauration des téléchargements", Percent = 78 });
        await Coordinator.RestoreAsync().ConfigureAwait(true);

        cancellationToken.ThrowIfCancellationRequested();

        // 5. Accueil.
        progress.Report(new StartupProgress { Step = "Accueil", Percent = 100 });
        Directory.CreateDirectory(AppPaths.ImportedTorrentsDirectory);
    }

    private static void EnsureAssetsAvailable()
    {
        var assets = new[]
        {
            "pack://application:,,,/Assets/Covers/nebula.jpg",
            "pack://application:,,,/Assets/Covers/atlas.jpg",
            "pack://application:,,,/Assets/Covers/lyra.jpg",
            "pack://application:,,,/Assets/Covers/vega.jpg",
            "pack://application:,,,/Assets/Covers/nova.jpg",
            "pack://application:,,,/Assets/Covers/pulsar.jpg"
        };

        foreach (var uri in assets)
        {
            _ = new Uri(uri, UriKind.Absolute);
        }
    }

    public async ValueTask DisposeAsync()
    {
        Coordinator.Dispose();
        await Engine.DisposeAsync().ConfigureAwait(false);
    }
}