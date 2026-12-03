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

    public bool HasCover => !string.IsNullOrWhiteSpace(CoverPath);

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

    public LibraryViewModel(AppServices services)
    {
        _services = services;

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

    public ObservableCollection<LibraryRowViewModel> Items { get; } = new();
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
                CoverPath = item?.CoverPath ?? string.Empty,
                Category = item?.Category ?? string.Empty
            });
        }

        OnPropertyChanged(nameof(HasItems));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(CountText));
    }
}
