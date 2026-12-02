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

            var association = _services.CatalogLinks.Get(Item.Id);
            if (association is null || !association.IsValid)
            {
                _services.Notifications.Warning("Aucune source associée",
                    "Cet élément du catalogue est une démonstration. Associez un fichier .torrent ou un lien magnet dont la distribution est autorisée pour lancer un téléchargement réel.");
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

        AssociateCommand = new AsyncRelayCommand(async () =>
        {
            if (Item is null)
                return;

            var path = ShellService.PickTorrentFile();
            if (path is null)
                return;

            try
            {
                var preview = await Sirius.Torrenting.TorrentEngine.InspectAsync(path);
                _services.CatalogLinks.Set(new TorrentAssociation
                {
                    CatalogItemId = Item.Id,
                    TorrentFilePath = path,
                    DisplayName = preview.Name,
                    SizeBytes = preview.SizeBytes,
                    AssociatedUtc = DateTime.UtcNow
                });

                _services.Notifications.Success("Source associée",
                    $"{preview.Name} — {preview.FileCount} fichier(s), {ByteFormatter.Format(preview.SizeBytes)}. INSTALLER lancera le téléchargement réel.");

                RefreshItem();
            }
            catch (Exception ex)
            {
                _services.Notifications.Error("Fichier .torrent invalide", ex.Message);
            }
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
                OnPropertyChanged(nameof(Destination));
                OnPropertyChanged(nameof(InstallLabel));
                OnPropertyChanged(nameof(DemoNotice));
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

    public bool HasSource => Item?.HasTorrentSource == true;

    public string SourceStatus => HasSource ? "Source BitTorrent associée" : "Démonstration — aucune source";

    public string SourceDetail => Item?.Association is { } association
        ? string.IsNullOrWhiteSpace(association.TorrentFilePath)
            ? (association.MagnetUri ?? "—")
            : Path.GetFileName(association.TorrentFilePath)
        : "Aucun fichier .torrent ou lien magnet associé";

    public string Destination => Path.Combine(_services.Settings.Current.DownloadDirectory, Sanitize(Item?.Title ?? "SIRIUS"));

    public string InstallLabel => HasSource ? "INSTALLER" : "INSTALLER (source requise)";

    public string DemoNotice => Item?.IsDemo == true
        ? "Carte de démonstration : aucun média n'est fourni par SIRIUS."
        : string.Empty;

    public ICommand BackCommand { get; }
    public ICommand InstallCommand { get; }
    public ICommand AssociateCommand { get; }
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