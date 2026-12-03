using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using Sirius.App.Services;
using Sirius.App.Views;
using Sirius.Core.Common;

namespace Sirius.App.ViewModels;

public sealed class LibraryRowViewModel
{
    public required Guid Id { get; init; }
    public required string Name { get; init; }
    public required long SizeBytes { get; init; }
    public required DateTime CompletedUtc { get; init; }
    public required string Location { get; init; }
    public string? InfoHash { get; init; }

    /// <summary>Programme principal à lancer (null si le contenu n'est pas exécutable).</summary>
    public string? ExecutablePath { get; init; }

    /// <summary>Niveau d'abonnement exigé par la fiche d'origine.</summary>
    public int RequiredTier { get; init; }

    /// <summary>Visuel de la fiche d'origine, pour retrouver l'interface de l'accueil.</summary>
    public string CoverPath { get; init; } = string.Empty;

    public string Category { get; init; } = string.Empty;

    public bool HasCover => !string.IsNullOrWhiteSpace(CoverPath) &&
        (System.IO.File.Exists(CoverPath) ||
         CoverPath.StartsWith("pack://", StringComparison.OrdinalIgnoreCase) ||
         CoverPath.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) ||
         CoverPath.StartsWith("Assets\\", StringComparison.OrdinalIgnoreCase));

    /// <summary>Deux lettres affichées quand aucun visuel n'est disponible.</summary>
    public string Initials
    {
        get
        {
            var mots = Name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (mots.Length == 0)
                return "SIRIUS";

            return mots.Length == 1
                ? mots[0][..Math.Min(2, mots[0].Length)].ToUpperInvariant()
                : $"{char.ToUpperInvariant(mots[0][0])}{char.ToUpperInvariant(mots[1][0])}";
        }
    }

    public bool CanLaunch => ExecutablePath is not null;

    public string TierBadge => RequiredTier switch
    {
        1 => "NIVEAU 1",
        2 => "NIVEAU 2",
        3 => "NIVEAU 3",
        _ => "LIBRE"
    };

    public string LaunchHint => CanLaunch
        ? System.IO.Path.GetFileName(ExecutablePath!)
        : "Aucun programme dans ce contenu";

    public string SizeText => ByteFormatter.Format(SizeBytes);
    public string DateText => CompletedUtc.ToLocalTime().ToString("dd MMMM yyyy • HH:mm");
}

public sealed class LibraryViewModel : ObservableObject
{
    private readonly AppServices _services;
    private MainViewModel? _shell;

    public LibraryViewModel(AppServices services)
    {
        _services = services;

        // Un clic sur une carte ouvre la même fiche que l'accueil, avec
        // JOUER à la place d'INSTALLER et DÉSINSTALLER à la place du dossier.
        OpenCommand = new RelayCommand(parameter =>
        {
            if (parameter is LibraryRowViewModel row)
                _shell?.OpenLibraryItem(row);
        });

        OpenFolderCommand = new RelayCommand(parameter =>
        {
            if (parameter is LibraryRowViewModel row)
                ShellService.OpenFolder(row.Location);
        });

        RefreshCommand = new RelayCommand(Refresh);

        // La bibliothèque est le seul endroit d'où un contenu installé se lance.
        LaunchCommand = new AsyncRelayCommand(async parameter =>
        {
            if (parameter is not LibraryRowViewModel row || row.ExecutablePath is null)
                return;

            // Double contrôle : cache local puis serveur.
            if (!_services.Subscription.HasActive)
                await _services.Subscription.VerifyAsync().ConfigureAwait(true);

            if (!_services.Subscription.CanLaunch(row.RequiredTier))
            {
                var needed = row.RequiredTier switch
                {
                    1 => "le niveau 1 (petits jeux)",
                    2 => "le niveau 2 (petits et moyens jeux)",
                    3 => "le niveau 3 (tous les jeux)",
                    _ => "un abonnement actif"
                };

                _services.Notifications.Warning("Abonnement insuffisant",
                    $"Ce contenu demande {needed}. Gérez votre abonnement dans Paramètres.");
                return;
            }

            if (_services.Vault.Launch(row.ExecutablePath, out var message))
                _services.Notifications.Success("Lancement", $"{message} démarré depuis SIRIUS.");
            else
                _services.Notifications.Error("Lancement impossible", message);
        });

        // Désinstallation : confirmation obligatoire, puis suppression réelle.
        UninstallCommand = new AsyncRelayCommand(async parameter =>
        {
            if (parameter is not LibraryRowViewModel row)
                return;

            var confirmed = ConfirmDialog.Ask(
                "Désinstaller ce contenu ?",
                $"« {row.Name} » sera supprimé du disque ({row.SizeText}). Cette action est définitive.",
                "DÉSINSTALLER");

            if (!confirmed)
                return;

            var ok = await Task.Run(() => _services.Vault.Uninstall(row.Location, out var text)).ConfigureAwait(true);

            if (!ok)
            {
                _services.Notifications.Error("Désinstallation impossible",
                    "Fermez le programme puis réessayez.");
                return;
            }

            _services.Library.Remove(row.Id);
            _services.Notifications.Success("Désinstallé", $"« {row.Name} » a été supprimé.");
            Refresh();
        });
    }

    public void Attach(MainViewModel shell) => _shell = shell;

    public ObservableCollection<LibraryRowViewModel> Items { get; } = new();
    public ICommand OpenCommand { get; }
    public ICommand OpenFolderCommand { get; }
    public ICommand RefreshCommand { get; }
    public ICommand LaunchCommand { get; }
    public ICommand UninstallCommand { get; }

    public bool HasItems => Items.Count > 0;
    public bool IsEmpty => Items.Count == 0;
    public string CountText => $"{Items.Count} contenu(s) installé(s) — lancement et désinstallation depuis cet écran";

    public void Refresh()
    {
        Items.Clear();

        foreach (var entry in _services.Library.GetAll())
        {
            var item = string.IsNullOrWhiteSpace(entry.CatalogItemId)
                ? null
                : _services.Catalog.Get(entry.CatalogItemId!);

            Items.Add(new LibraryRowViewModel
            {
                Id = entry.Id,
                Name = entry.Name,
                SizeBytes = entry.SizeBytes,
                CompletedUtc = entry.CompletedUtc,
                Location = entry.Location,
                InfoHash = entry.InfoHash,
                ExecutablePath = ContentVault.FindLaunchExecutable(entry.Location),
                RequiredTier = item?.RequiredTier ?? 0,
                CoverPath = ResolveCover(entry, item),
                Category = item?.Category ?? string.Empty
            });
        }

        OnPropertyChanged(nameof(HasItems));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(CountText));
    }

    /// <summary>
    /// Visuel d'un contenu installé : celui de la fiche d'origine, sinon une
    /// correspondance par titre, sinon une image présente dans le dossier.
    /// </summary>
    private string ResolveCover(Sirius.Core.Models.LibraryEntry entry, Sirius.Core.Models.CatalogItem? item)
    {
        // 1. Le visuel mémorisé à l'installation : il survit à la suppression
        //    de la fiche côté serveur.
        if (!string.IsNullOrWhiteSpace(entry.CoverPath) &&
            (LooksLikeResource(entry.CoverPath) || System.IO.File.Exists(entry.CoverPath)))
            return entry.CoverPath;

        // 2. La fiche d'origine, si elle existe encore.
        if (item is not null && !string.IsNullOrWhiteSpace(item.CoverPath))
            return item.CoverPath;

        // 3. Le .torrent d'origine : il pointe vers la fiche même si le contenu
        //    a été renommé (par exemple « GTA.6.Recomp-… » pour « Grand Theft Auto VI »).
        if (!string.IsNullOrWhiteSpace(entry.TorrentPath))
        {
            var association = _services.CatalogLinks.All.FirstOrDefault(a =>
                !string.IsNullOrWhiteSpace(a.TorrentFilePath) &&
                string.Equals(a.TorrentFilePath, entry.TorrentPath, StringComparison.OrdinalIgnoreCase));

            var parTorrent = association is null ? null : _services.Catalog.Get(association.CatalogItemId);

            if (parTorrent is not null && !string.IsNullOrWhiteSpace(parTorrent.CoverPath))
                return parTorrent.CoverPath;
        }

        // 4. Une fiche dont le titre correspond (nom du contenu ou du torrent).
        foreach (var titre in new[] { entry.Name, entry.SourceTitle })
        {
            if (string.IsNullOrWhiteSpace(titre))
                continue;

            var correspondance = _services.Catalog.GetAll().FirstOrDefault(i =>
                !string.IsNullOrWhiteSpace(i.Title) &&
                !string.IsNullOrWhiteSpace(i.CoverPath) &&
                (titre!.Contains(i.Title, StringComparison.OrdinalIgnoreCase) ||
                 i.Title.Contains(titre, StringComparison.OrdinalIgnoreCase)));

            if (correspondance is not null)
                return correspondance.CoverPath;
        }

        // 5. Une image présente dans le dossier installé.
        return FindLocalCover(entry.Location);
    }

    private static bool LooksLikeResource(string path)
        => path.StartsWith("pack://", StringComparison.OrdinalIgnoreCase) ||
           path.StartsWith("Assets/", StringComparison.OrdinalIgnoreCase) ||
           path.StartsWith("Assets\\", StringComparison.OrdinalIgnoreCase);

    private static string FindLocalCover(string dossier)
    {
        if (string.IsNullOrWhiteSpace(dossier) || !System.IO.Directory.Exists(dossier))
            return string.Empty;

        try
        {
            var images = System.IO.Directory
                .EnumerateFiles(dossier, "*", System.IO.SearchOption.TopDirectoryOnly)
                .Where(f =>
                {
                    var extension = System.IO.Path.GetExtension(f);
                    return extension.Equals(".jpg", StringComparison.OrdinalIgnoreCase) ||
                           extension.Equals(".jpeg", StringComparison.OrdinalIgnoreCase) ||
                           extension.Equals(".png", StringComparison.OrdinalIgnoreCase) ||
                           extension.Equals(".webp", StringComparison.OrdinalIgnoreCase);
                })
                .ToList();

            if (images.Count == 0)
                return string.Empty;

            var preferee = images.FirstOrDefault(f =>
            {
                var nom = System.IO.Path.GetFileNameWithoutExtension(f);
                return nom.Equals("cover", StringComparison.OrdinalIgnoreCase) ||
                       nom.Equals("jaquette", StringComparison.OrdinalIgnoreCase) ||
                       nom.Equals("folder", StringComparison.OrdinalIgnoreCase) ||
                       nom.Equals("logo", StringComparison.OrdinalIgnoreCase) ||
                       nom.Equals("icon", StringComparison.OrdinalIgnoreCase);
            });

            return preferee ?? images[0];
        }
        catch
        {
            return string.Empty;
        }
    }
}
