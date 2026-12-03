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
    }

    public void Attach(MainViewModel shell) => _shell = shell;

    public ObservableCollection<CatalogItemViewModel> Featured { get; } = new();
    public ObservableCollection<CatalogItemViewModel> Catalog { get; } = new();
    public ObservableCollection<ActivityRow> Activity { get; } = new();

    public ICommand OpenItemCommand { get; }
    public ICommand ImportTorrentCommand { get; }
    public ICommand NavigateCommand { get; }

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

    /// <summary>Fiche mise en avant, s'il y en a une sur le serveur.</summary>
    public string HeroActionId => HeroItem?.Id ?? string.Empty;

    public string HeroActionText => HeroItem is null
        ? "Catalogue vide"
        : $"Découvrir {HeroItem.Title}";

    public bool HasCatalog => _services.Catalog.Count > 0;

    private Sirius.Core.Models.CatalogItem? HeroItem =>
        _services.Catalog.GetFeatured().FirstOrDefault() ?? _services.Catalog.GetAll().FirstOrDefault();

    public bool HasActivity => Activity.Count > 0;
    public bool HasFeatured => Featured.Count > 0;

    public void Refresh()
    {
        Featured.Clear();
        Catalog.Clear();
        Activity.Clear();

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
        OnPropertyChanged(nameof(HeroActionId));
        OnPropertyChanged(nameof(HeroActionText));
        OnPropertyChanged(nameof(HasCatalog));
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