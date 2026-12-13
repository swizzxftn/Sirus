using System.IO;
using System.Windows.Input;
using Sirius.App.Services;
using Sirius.App.Views;
using Sirius.Core.Common;
using Sirius.Core.Models;

namespace Sirius.App.ViewModels;

public sealed class DetailViewModel : ObservableObject
{
    private readonly AppServices _services;
    private MainViewModel? _shell;
    private CatalogItemViewModel? _item;
    private LibraryRowViewModel? _libraryRow;
    private bool _isOpen;

    public DetailViewModel(AppServices services)
    {
        _services = services;

        BackCommand = new RelayCommand(Close);

        PrimaryCommand = new AsyncRelayCommand(async () =>
        {
            if (IsLibraryMode)
            {
                LaunchInstalled();
                return;
            }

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

        // L'installation et l'action principale sont la même opération : le
        // bouton INSTALLER de la fiche passe par le même chemin.
        InstallCommand = PrimaryCommand;

        UninstallCommand = new AsyncRelayCommand(async () =>
        {
            if (LibraryRow is null)
                return;

            var confirme = ConfirmDialog.Ask(
                "Désinstaller ce contenu ?",
                $"« {LibraryRow.Name} » sera supprimé du disque ({LibraryRow.SizeText}). Cette action est définitive.",
                "DÉSINSTALLER");

            if (!confirme)
                return;

            var dossier = LibraryRow.Location;
            var ok = await Task.Run(() => _services.Vault.Uninstall(dossier, out _)).ConfigureAwait(true);

            if (!ok)
            {
                _services.Notifications.Error("Désinstallation impossible", "Fermez le programme puis réessayez.");
                return;
            }

            _services.Library.Remove(LibraryRow.Id);
            _services.Notifications.Success("Désinstallé", $"« {LibraryRow.Name} » a été supprimé.");
            Close();
            _shell?.Library.Refresh();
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
                OnPropertyChanged(nameof(HasCover));
                OnPropertyChanged(nameof(HasNoCover));
                OnPropertyChanged(nameof(Initials));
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

    public LibraryRowViewModel? LibraryRow => _libraryRow;

    /// <summary>Fiche ouverte depuis la bibliothèque (contenu installé).</summary>
    public bool IsLibraryMode => _libraryRow is not null;

    public string HeaderEyebrow => IsLibraryMode ? "CONTENU INSTALLÉ" : "DÉTAIL DU CATALOGUE";

    /// <summary>Fiche annoncée : le bouton principal devient un compte à rebours.</summary>
    public bool IsComingSoon => !IsLibraryMode && Item?.IsComingSoon == true;

    public string PrimaryActionText => IsLibraryMode
        ? "JOUER"
        : IsComingSoon
            ? $"SORTIE DANS {Item!.Item.DaysUntilRelease} JOURS"
            : InstallLabel;

    /// <summary>
    /// Le bouton principal n'est actif que si le contenu a une source **et** si
    /// l'abonnement couvre son niveau : sinon il reste grisé et ne réagit pas.
    /// </summary>
    public bool PrimaryActionEnabled => IsComingSoon
        ? false
        : IsLibraryMode
            ? _libraryRow?.CanLaunch == true && _services.Subscription.CanLaunch(_libraryRow?.RequiredTier ?? 0)
            : HasSource && _services.Subscription.CanLaunch(Item?.RequiredTier ?? 0);

    public string? PrimaryActionTooltip => IsComingSoon
        ? $"{Item!.ReleaseLabel} — la fiche sera installable ce jour-là"
        : IsMissingTier
        ? $"Abonnement niveau {Item?.RequiredTier} requis : rendez-vous dans Paramètres → Abonnement"
        : null;

    /// <summary>Vrai quand seul l'abonnement bloque (la source, elle, existe).</summary>
    public bool IsMissingTier => !IsLibraryMode
        ? Item is not null && HasSource && !_services.Subscription.CanLaunch(Item.RequiredTier)
        : _libraryRow is not null && !_services.Subscription.CanLaunch(_libraryRow.RequiredTier);

    public string Title => Item?.Title ?? string.Empty;
    public string Description => Item?.Description ?? string.Empty;
    public string Category => Item?.Category ?? string.Empty;
    public string CoverPath => IsLibraryMode
        ? _libraryRow?.CoverPath ?? string.Empty
        : Item?.CoverPath ?? string.Empty;

    public bool HasCover => IsLibraryMode ? _libraryRow?.HasCover == true : Item?.HasCover == true;

    public bool HasNoCover => !HasCover;

    public string Initials => IsLibraryMode
        ? _libraryRow?.Initials ?? "SR"
        : Item?.Initials ?? "SR";
    public string SizeText => IsLibraryMode
        ? _libraryRow?.SizeText ?? "—"
        : Item?.SizeLabel ?? "—";
    public string LicenseText => Item?.License ?? "—";

    public bool HasSource => Item is { HasSource: true };

    /// <summary>Court, pour tenir sur une ligne : le détail est juste en dessous.</summary>
    public string SourceStatus => IsLibraryMode
        ? "Installé sur ce disque"
        : Item is { HasDirectSource: true } ? "Lien direct (HTTPS)"
        : HasSource ? "BitTorrent" : "Aucune source";

    public string SourceDetail => IsLibraryMode
        ? _libraryRow?.Location ?? "—"
        : Item?.Association is { } association
        ? string.IsNullOrWhiteSpace(association.TorrentFilePath)
            ? (association.MagnetUri ?? "—")
            : Path.GetFileName(association.TorrentFilePath)
        : "Aucun fichier .torrent associé";

    public string Destination => IsLibraryMode
        ? _libraryRow?.Location ?? "—"
        : Path.Combine(_services.Settings.Current.DownloadDirectory, Sanitize(Item?.Title ?? "SIRIUS"));

    /// <summary>Formulation du niveau manquant, réutilisée par l'interface.</summary>
    public string TierRequirementText => TierNames.Requirement(Item?.RequiredTier ?? 0);

    public string TierText => Item?.RequiredTier switch
    {
        > 0 and <= 3 => TierNames.Label(Item.RequiredTier),
        _ => IsLibraryMode ? "Contenu hors catalogue" : "Accès libre"
    };

    /// <summary>Vrai si l'abonnement en cours ne couvre pas cette fiche.</summary>
    public bool IsTierLocked => Item is not null && !_services.Subscription.CanLaunch(Item.RequiredTier);

    public string InstallLabel => Item is { HasDirectSource: true }
        ? "TÉLÉCHARGER"
        : HasSource ? "INSTALLER" : "INSTALLER (source requise)";

    /// <summary>Explication affichée dans la fiche : plus aucune association manuelle.</summary>
    public string SourceHint => IsLibraryMode
        ? "Ce contenu est installé. Utilisez JOUER : le programme ne démarre jamais depuis l'Explorateur."
        : Item is { HasDirectSource: true }
        ? "Le fichier est hébergé sur le serveur du catalogue et téléchargé en HTTPS. Rien n'est livré avec l'application : seule la copie téléchargée arrive sur ce disque."
        : HasSource
            ? "Le .torrent vient du catalogue en ligne (Supabase), pas de ce disque. Le bouton lance le téléchargement, puis le contenu est installé dans DESTINATION."
            : "Aucune source pour cette fiche. Ajoutez-la dans SIRIUS Admin : c'est le catalogue en ligne qui alimente l'application.";


    public ICommand BackCommand { get; }
    public ICommand InstallCommand { get; }
    public ICommand PrimaryCommand { get; }
    public ICommand UninstallCommand { get; }
    public ICommand OpenDestinationCommand { get; }

    public void Open(CatalogItemViewModel item)
    {
        _libraryRow = null;
        _services.Recent.MarkViewed(item.Id);
        Item = item;
        RaiseMode();
        IsOpen = true;
    }

    /// <summary>
    /// Ouvre un contenu installé dans la même fiche : le bouton principal
    /// devient JOUER, et la désinstallation prend la place du dossier cible.
    /// </summary>
    public void OpenLibrary(LibraryRowViewModel row)
    {
        _libraryRow = row;

        var item = new CatalogItem
        {
            Id = $"biblio-{row.Id}",
            Title = row.Name,
            Category = string.IsNullOrWhiteSpace(row.Category) ? "Contenu installé" : row.Category,
            Description = $"Installé le {row.CompletedUtc.ToLocalTime():dd MMMM yyyy à HH:mm}. " +
                          $"{row.SizeText} sur le disque. Le programme se lance uniquement depuis SIRIUS.",
            CoverPath = row.CoverPath,
            RequiredTier = row.RequiredTier
        };

        Item = new CatalogItemViewModel(item, null);
        RaiseMode();
        IsOpen = true;
    }

    public void Close() => IsOpen = false;

    /// <summary>Joue le contenu installé, après contrôle de l'abonnement.</summary>
    private async void LaunchInstalled()
    {
        var row = _libraryRow;
        if (row?.ExecutablePath is null)
        {
            _services.Notifications.Warning("Lancement impossible", "Aucun programme dans ce contenu.");
            return;
        }

        if (!_services.Subscription.HasActive)
            await _services.Subscription.VerifyAsync().ConfigureAwait(true);

        if (!_services.Subscription.CanLaunch(row.RequiredTier))
        {
            _services.Notifications.Warning("Abonnement insuffisant",
                $"Ce contenu demande {TierRequirementText}. Gérez votre abonnement dans Paramètres.");
            return;
        }

        if (_services.Vault.Launch(row.ExecutablePath, out var message))
        {
            _services.Notifications.Success("Lancement", $"{message} démarré depuis SIRIUS.");
            Close();
        }
        else
        {
            _services.Notifications.Error("Lancement impossible", message);
        }
    }

    private void RaiseMode()
    {
        OnPropertyChanged(nameof(IsLibraryMode));
        OnPropertyChanged(nameof(LibraryRow));
        OnPropertyChanged(nameof(HeaderEyebrow));
        OnPropertyChanged(nameof(PrimaryActionText));
        OnPropertyChanged(nameof(PrimaryActionEnabled));
        OnPropertyChanged(nameof(PrimaryActionTooltip));
        OnPropertyChanged(nameof(IsMissingTier));
        OnPropertyChanged(nameof(SourceStatus));
        OnPropertyChanged(nameof(SourceDetail));
        OnPropertyChanged(nameof(SourceHint));
        OnPropertyChanged(nameof(Destination));
        OnPropertyChanged(nameof(InstallLabel));
        OnPropertyChanged(nameof(HasSource));
        OnPropertyChanged(nameof(TierText));
        OnPropertyChanged(nameof(IsTierLocked));
        OnPropertyChanged(nameof(SizeText));
    }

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