using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using Sirius.App.Services;
using Sirius.Core.Common;
using Sirius.Core.Models;

namespace Sirius.App.ViewModels;

public sealed class ActivityRow
{
    public string Title { get; init; } = string.Empty;
    public string Subtitle { get; init; } = string.Empty;
    public string Badge { get; init; } = string.Empty;
    public string TimeLabel { get; init; } = string.Empty;
    public string Accent { get; init; } = "#FF9292A0";
}

public sealed class HomeViewModel : ObservableObject
{
    private readonly AppServices _services;
    private MainViewModel? _shell;

    public HomeViewModel(AppServices services)
    {
        _services = services;

        OpenItemCommand = new RelayCommand(parameter =>
        {
            if (parameter is CatalogItemViewModel item)
                _shell?.OpenDetail(item);
            else if (parameter is string id && BuildItem(id) is { } built)
                _shell?.OpenDetail(built);
        });

        ImportTorrentCommand = new AsyncRelayCommand(async () =>
        {
            var path = ShellService.PickTorrentFile();
            if (path is null)
                return;

            var snapshot = await _services.Coordinator.StartTorrentAsync(path);
            if (snapshot is not null)
            {
                _services.Notifications.Success("Import réussi", "Le moteur BitTorrent a démarré le téléchargement réel.");
                _shell?.Navigate("downloads");
            }
        });

        NavigateCommand = new RelayCommand(parameter =>
        {
            if (parameter is string key)
                _shell?.Navigate(key);
        });

        PlayRecentCommand = new RelayCommand(parameter =>
        {
            if (parameter is LibraryRowViewModel row)
                _shell?.OpenLibraryItem(row);
        });

        DetailCommand = new RelayCommand(parameter =>
        {
            if (parameter is CatalogItemViewModel item)
                _shell?.OpenDetail(item);
            else if (Hero is { } vedette)
                _shell?.OpenDetail(vedette);
        });

        PlayHeroCommand = new RelayCommand(_ =>
        {
            if (Hero is not { } vedette)
                return;

            var installé = _services.Library.GetAll().FirstOrDefault(e =>
                !string.IsNullOrWhiteSpace(e.CatalogItemId) &&
                string.Equals(e.CatalogItemId, vedette.Id, StringComparison.OrdinalIgnoreCase));

            if (installé is not null)
            {
                var row = new LibraryRowViewModel
                {
                    Id = installé.Id,
                    Name = installé.Name,
                    SizeBytes = installé.SizeBytes,
                    CompletedUtc = installé.CompletedUtc,
                    Location = installé.Location,
                    InfoHash = installé.InfoHash,
                    ExecutablePath = ContentVault.FindLaunchExecutable(installé.Location),
                    RequiredTier = vedette.RequiredTier,
                    CoverPath = CoverLookup.Resolve(installé, _services.Catalog, _services.CatalogLinks),
                    Category = vedette.Category
                };

                _shell?.OpenLibraryItem(row);
                return;
            }

            _shell?.OpenDetail(vedette);
        });
    }

    public void Attach(MainViewModel shell) => _shell = shell;

    public ObservableCollection<CatalogItemViewModel> Featured { get; } = new();
    public ObservableCollection<LibraryRowViewModel> RecentlyPlayed { get; } = new();
    public ObservableCollection<CatalogItemViewModel> Catalog { get; } = new();
    public ObservableCollection<ActivityRow> Activity { get; } = new();

    public ICommand OpenItemCommand { get; }
    public ICommand ImportTorrentCommand { get; }
    public ICommand NavigateCommand { get; }
    public ICommand PlayRecentCommand { get; }
    public ICommand DetailCommand { get; }
    public ICommand PlayHeroCommand { get; }

    public string WelcomeEyebrow => "VOTRE UNIVERS NUMÉRIQUE";
    public string WelcomeTitle => "Bienvenue dans SIRIUS";
    public string WelcomeSubtitle
    {
        get
        {
            var vedette = _services.Catalog.GetFeatured().FirstOrDefault()?.Title;

            return string.IsNullOrWhiteSpace(vedette)
                ? "Le catalogue publié sur le serveur, un moteur BitTorrent embarqué et vos téléchargements réels, réunis dans une interface sans compromis."
                : $"{vedette} à la une, un moteur BitTorrent embarqué et vos téléchargements réels, réunis dans une interface sans compromis.";
        }
    }

    /// <summary>Fiche mise en avant : celle marquée « à la une » du serveur.</summary>
    public CatalogItemViewModel? Hero => Featured.FirstOrDefault() ?? Catalog.FirstOrDefault();

    public bool HasHero => Hero is not null;
    public bool HasCatalog => Catalog.Count > 0;
    public bool HasRecent => RecentlyPlayed.Count > 0;

    public string HeroTitle => Hero?.Title ?? "Aucun jeu publié";
    public string HeroDescription => Hero?.Description ?? "Le catalogue apparaîtra ici dès qu'une fiche sera publiée sur le serveur.";
    public string HeroCategory => Hero?.Category ?? string.Empty;
    public string HeroCover => Hero?.CoverPath ?? string.Empty;
    public bool HeroHasCover => Hero?.HasCover == true;
    public string HeroInitials => Hero?.Initials ?? "SR";
    public string HeroSize => Hero?.SizeLabel ?? "—";
    public string HeroTier => Hero?.TierLabel ?? "LIBRE";
    public bool HeroInstalled => Hero is not null && _services.Library.GetAll().Any(e =>
        !string.IsNullOrWhiteSpace(e.CatalogItemId) &&
        string.Equals(e.CatalogItemId, Hero.Id, StringComparison.OrdinalIgnoreCase));

    public string HeroActionText => Hero is null ? "Aucun jeu" : HeroInstalled ? "JOUER" : "INSTALLER";

    public bool HasActivity => Activity.Count > 0;
    public bool HasFeatured => Featured.Count > 0;

    public void Refresh()
    {
        Featured.Clear();
        Catalog.Clear();
        Activity.Clear();
        RecentlyPlayed.Clear();

        foreach (var entry in _services.Library.GetAll().OrderByDescending(e => e.CompletedUtc).Take(6))
        {
            RecentlyPlayed.Add(new LibraryRowViewModel
            {
                Id = entry.Id,
                Name = entry.Name,
                SizeBytes = entry.SizeBytes,
                CompletedUtc = entry.CompletedUtc,
                Location = entry.Location,
                InfoHash = entry.InfoHash,
                ExecutablePath = ContentVault.FindLaunchExecutable(entry.Location),
                CoverPath = CoverLookup.Resolve(entry, _services.Catalog, _services.CatalogLinks),
                Category = _services.Catalog.Get(entry.CatalogItemId ?? string.Empty)?.Category ?? string.Empty
            });
        }

        foreach (var item in _services.Catalog.GetAll())
            Catalog.Add(BuildItem(item)!);

        foreach (var item in _services.Catalog.GetFeatured())
            Featured.Add(BuildItem(item)!);

        foreach (var entry in _services.Library.GetAll().Take(4))
        {
            Activity.Add(new ActivityRow
            {
                Title = entry.Name,
                Subtitle = $"{ByteFormatter.Format(entry.SizeBytes)} • {entry.Location}",
                Badge = "BIBLIOTHÈQUE",
                TimeLabel = entry.CompletedUtc.ToLocalTime().ToString("dd/MM HH:mm"),
                Accent = "#FF7CE0B0"
            });
        }

        foreach (var record in _services.Coordinator.Records
                     .Where(r => !r.Completed)
                     .OrderByDescending(r => r.AddedUtc)
                     .Take(4))
        {
            Activity.Add(new ActivityRow
            {
                Title = record.DisplayName,
                Subtitle = $"{ByteFormatter.Format(record.DownloadedBytes)} / {ByteFormatter.Format(record.TotalBytes)}",
                Badge = "TÉLÉCHARGEMENT",
                TimeLabel = record.AddedUtc.ToLocalTime().ToString("dd/MM HH:mm"),
                Accent = "#FF9FB4FF"
            });
        }

        OnPropertyChanged(nameof(WelcomeSubtitle));
        OnPropertyChanged(nameof(Hero));
        OnPropertyChanged(nameof(HasHero));
        OnPropertyChanged(nameof(HeroTitle));
        OnPropertyChanged(nameof(HeroDescription));
        OnPropertyChanged(nameof(HeroCategory));
        OnPropertyChanged(nameof(HeroCover));
        OnPropertyChanged(nameof(HeroHasCover));
        OnPropertyChanged(nameof(HeroInitials));
        OnPropertyChanged(nameof(HeroSize));
        OnPropertyChanged(nameof(HeroTier));
        OnPropertyChanged(nameof(HeroInstalled));
        OnPropertyChanged(nameof(HeroActionText));
        OnPropertyChanged(nameof(HasCatalog));
        OnPropertyChanged(nameof(HasRecent));
        OnPropertyChanged(nameof(HasActivity));
        OnPropertyChanged(nameof(HasFeatured));
    }

    private CatalogItemViewModel? BuildItem(string id)
    {
        var item = _services.Catalog.Get(id);
        return item is null ? null : new CatalogItemViewModel(item, _services.CatalogLinks.Get(id));
    }

    private CatalogItemViewModel? BuildItem(CatalogItem item)
        => new(item, _services.CatalogLinks.Get(item.Id));
}