using System.IO;
using System.Windows.Input;
using Sirius.App.Services;
using Sirius.Core.Common;
using Sirius.Core.Models;

namespace Sirius.App.ViewModels;

public sealed class DetailViewModel : ObservableObject
{
    private readonly AppServices _services;
    private MainViewModel? _shell;
    private CatalogItemViewModel? _item;
    private bool _isOpen;

    public DetailViewModel(AppServices services)
    {
        _services = services;

        BackCommand = new RelayCommand(Close);

        InstallCommand = new AsyncRelayCommand(async () =>
        {
            if (Item is null)
                return;

            // L'installation exige un abonnement dont le niveau couvre la fiche.
            if (!_services.Subscription.HasActive)
                await _services.Subscription.VerifyAsync().ConfigureAwait(true);

            if (!_services.Subscription.CanLaunch(Item.RequiredTier))
            {
                _services.Notifications.Warning("Abonnement insuffisant",
                    $"« {Item.Title} » demande {TierRequirementText}. Gérez votre abonnement dans Paramètres.");
                return;
            }

            // Téléchargement direct : le fichier est récupéré en HTTPS, sans torrent.
            if (Item.HasDirectSource)
            {
                await _services.Coordinator.StartDirectAsync(
                    Item.Item.DirectUrl!, Item.Id, Item.Title, Item.Item.DirectSizeBytes);

                Close();
                _shell?.Navigate("downloads");
                return;
            }

            var association = _services.CatalogLinks.Get(Item.Id);

            // Le .torrent du catalogue en ligne n'a pas pu être récupéré au
            // démarrage : seconde tentative au moment d'installer.
            if ((association is null || !association.IsValid) &&
                !string.IsNullOrWhiteSpace(Item.Item.TorrentUrl))
            {
                await RemoteCatalog.EnsureTorrentAsync(
                    Item.Item, _services.CatalogLinks, _services.Settings.Current);

                association = _services.CatalogLinks.Get(Item.Id);
            }

            if (association is null || !association.IsValid)
            {
                _services.Notifications.Warning("Aucune source",
                    "Cette fiche n'a ni fichier direct ni .torrent. Ajoutez-en une dans SIRIUS Admin ou dans votre catalogue en ligne.");
                return;
            }

            try
            {
                if (!string.IsNullOrWhiteSpace(association.TorrentFilePath))
                {
                    var snapshot = await _services.Coordinator.StartTorrentAsync(
                        association.TorrentFilePath!, Item.Id, Item.Title);
                    if (snapshot is null)
                        return;
                }
                else
                {
                    var snapshot = await _services.Coordinator.StartMagnetAsync(
                        association.MagnetUri!, Item.Id, Item.Title);
                    if (snapshot is null)
                        return;
                }
            }
            catch (Exception ex)
            {
                _services.Notifications.Error("Téléchargement impossible", ex.Message);
                return;
            }

            Close();
            _shell?.Navigate("downloads");
        });

        OpenDestinationCommand = new RelayCommand(() =>
        {
            var folder = Path.Combine(_services.Settings.Current.DownloadDirectory, Sanitize(Item?.Title ?? "SIRIUS"));
            ShellService.OpenFolder(folder);
        });
    }

    public void Attach(MainViewModel shell) => _shell = shell;

    public CatalogItemViewModel? Item
    {
        get => _item;
        private set
        {
            if (SetProperty(ref _item, value))
            {
                OnPropertyChanged(nameof(Title));
                OnPropertyChanged(nameof(Description));
                OnPropertyChanged(nameof(Category));
                OnPropertyChanged(nameof(CoverPath));
                OnPropertyChanged(nameof(SizeText));
                OnPropertyChanged(nameof(LicenseText));
                OnPropertyChanged(nameof(HasSource));
                OnPropertyChanged(nameof(SourceStatus));
                OnPropertyChanged(nameof(SourceDetail));
                OnPropertyChanged(nameof(SourceHint));
                OnPropertyChanged(nameof(Destination));
                OnPropertyChanged(nameof(InstallLabel));
                OnPropertyChanged(nameof(TierText));
                OnPropertyChanged(nameof(IsTierLocked));
            }
        }
    }

    public bool IsOpen { get => _isOpen; private set => SetProperty(ref _isOpen, value); }

    public string Title => Item?.Title ?? string.Empty;
    public string Description => Item?.Description ?? string.Empty;
    public string Category => Item?.Category ?? string.Empty;
    public string CoverPath => Item?.CoverPath ?? string.Empty;
    public string SizeText => Item?.SizeLabel ?? "—";
    public string LicenseText => Item?.License ?? "—";

    public bool HasSource => Item is { HasSource: true };

    public string SourceStatus => HasSource ? "Source BitTorrent associée" : "Aucune source associée";

    public string SourceDetail => Item?.Association is { } association
        ? string.IsNullOrWhiteSpace(association.TorrentFilePath)
            ? (association.MagnetUri ?? "—")
            : Path.GetFileName(association.TorrentFilePath)
        : "Aucun fichier .torrent ou lien magnet associé";

    public string Destination => Path.Combine(_services.Settings.Current.DownloadDirectory, Sanitize(Item?.Title ?? "SIRIUS"));

    /// <summary>Formulation du niveau manquant, réutilisée par l'interface.</summary>
    public string TierRequirementText => Item?.RequiredTier switch
    {
        1 => "le niveau 1 (petits jeux)",
        2 => "le niveau 2 (petits et moyens jeux)",
        3 => "le niveau 3 (tous les jeux)",
        _ => "un abonnement actif"
    };

    public string TierText => Item?.RequiredTier switch
    {
        1 => "Niveau 1 — petits jeux",
        2 => "Niveau 2 — petits et moyens jeux",
        3 => "Niveau 3 — tous les jeux",
        _ => "Accès libre"
    };

    /// <summary>Vrai si l'abonnement en cours ne couvre pas cette fiche.</summary>
    public bool IsTierLocked => Item is not null && !_services.Subscription.CanLaunch(Item.RequiredTier);

    public string InstallLabel => Item is { HasDirectSource: true }
        ? "TÉLÉCHARGER"
        : HasSource ? "INSTALLER" : "INSTALLER (source requise)";

    /// <summary>Explication affichée dans la fiche : plus aucune association manuelle.</summary>
    public string SourceHint => Item is { HasDirectSource: true }
        ? "Fichier servi directement par votre serveur (HTTPS) : le bouton lance un téléchargement classique, sans BitTorrent."
        : HasSource
            ? "Source BitTorrent fournie par le catalogue : le bouton lance ce téléchargement réel."
            : "Aucune source pour cette fiche. Ajoutez-la dans SIRIUS Admin ou dans votre catalogue en ligne (Supabase).";


    public ICommand BackCommand { get; }
    public ICommand InstallCommand { get; }
    public ICommand OpenDestinationCommand { get; }

    public void Open(CatalogItemViewModel item)
    {
        _services.Recent.MarkViewed(item.Id);
        Item = item;
        IsOpen = true;
    }

    public void Close() => IsOpen = false;

    public void RefreshItem()
    {
        if (Item is null)
            return;

        var catalogItem = _services.Catalog.Get(Item.Id);
        if (catalogItem is not null)
            Item = new CatalogItemViewModel(catalogItem, _services.CatalogLinks.Get(Item.Id));
    }

    private static string Sanitize(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleaned = new string(name.Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        return string.IsNullOrWhiteSpace(cleaned) ? "SIRIUS" : cleaned;
    }
}