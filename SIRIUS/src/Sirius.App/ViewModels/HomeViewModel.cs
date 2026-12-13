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

    public void Attach(MainViewModel shell)
    {
        _shell = shell;
        Refresh();
    }

    public ObservableCollection<CatalogItemViewModel> Featured { get; } = new();
    public ObservableCollection<LibraryRowViewModel> RecentlyPlayed { get; } = new();
    /// <summary>Cartes du catalogue, identiques à celles de la bibliothèque.</summary>
    public ObservableCollection<GameCardViewModel> Cards { get; } = new();

    /// <summary>Fiches qui ne sont pas « à la une » : elles remplissent la
    /// rangée « All games », pour qu'aucun jeu du catalogue ne reste invisible.</summary>
    public ObservableCollection<GameCardViewModel> Remaining { get; } = new();
    public ObservableCollection<ActivityRow> Activity { get; } = new();

    /// <summary>
    /// Fiche annoncée par le catalogue (compte à rebours dans l'administration).
    /// Elle ne figure ni dans « Popular Games » ni dans « All games » : elle
    /// occupe la grande carte « À venir », au centre de l'accueil.
    /// </summary>
    public CatalogItemViewModel? Soon { get; private set; }

    public bool HasSoon => Soon is not null;

    /// <summary>Pendant une recherche, la grande carte laisse la place aux résultats.</summary>
    public bool ShowSoon => HasSoon && !IsSearching;

    public string SoonTitle => Soon?.Title ?? string.Empty;
    public string SoonCategory => Soon?.Category ?? string.Empty;
    public string SoonCover => Soon?.CoverPath ?? string.Empty;
    public bool SoonHasCover => Soon?.HasCover == true;
    public string SoonInitials => Soon?.Initials ?? "SR";
    public string SoonDescription => Soon?.Description ?? string.Empty;
    public string SoonReleaseLabel => Soon?.ReleaseLabel ?? string.Empty;

    private TimeSpan ResteAvantSortie => Soon?.Item.ReleaseDateUtc is { } sortie && sortie > DateTime.UtcNow
        ? sortie - DateTime.UtcNow
        : TimeSpan.Zero;

    public string SoonDays => ((int)ResteAvantSortie.TotalDays).ToString();
    public string SoonHours => ResteAvantSortie.Hours.ToString("00");
    public string SoonMinutes => ResteAvantSortie.Minutes.ToString("00");
    public string SoonSeconds => ResteAvantSortie.Seconds.ToString("00");

    private System.Windows.Threading.DispatcherTimer? _minuteurSoon;

    private System.Windows.Threading.DispatcherTimer CreerMinuteurSoon()
    {
        var minuteur = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(1)
        };

        minuteur.Tick += (_, _) =>
        {
            if (Soon is null)
                return;

            OnPropertyChanged(nameof(SoonDays));
            OnPropertyChanged(nameof(SoonHours));
            OnPropertyChanged(nameof(SoonMinutes));
            OnPropertyChanged(nameof(SoonSeconds));
        };

        return minuteur;
    }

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
    public CatalogItemViewModel? Hero => Featured.FirstOrDefault() ?? Cards.FirstOrDefault()?.Item;

    public bool HasHero => Hero is not null;

    /// <summary>La bannière disparaît pendant une recherche, comme dans la maquette.</summary>
    public bool ShowFeatured => HasHero && !IsSearching;

    public bool IsSearching => !string.IsNullOrWhiteSpace(_search);

    public string Search
    {
        get => _search;
        set
        {
            if (!SetProperty(ref _search, value))
                return;

            ApplySearch();
        }
    }

    public string ResultCount => Cards.Count.ToString();

    public bool HasCatalog => Cards.Count > 0;

    /// <summary>Vrai dès qu'il reste des jeux hors « à la une ».</summary>
    public bool HasRemaining => Remaining.Count > 0;

    public string RemainingCount => Remaining.Count + (Remaining.Count > 1 ? " jeux" : " jeu");
    public bool HasRecent => RecentlyPlayed.Count > 0;

    public string HeroTitle => Hero?.Title ?? "Aucun jeu publié";
    public string HeroDescription => Hero?.Description ?? "Le catalogue apparaîtra ici dès qu'une fiche sera publiée sur le serveur.";
    public string HeroCategory => Hero?.Category ?? string.Empty;
    public string HeroCover => Hero?.CoverPath ?? string.Empty;
    public bool HeroHasCover => Hero?.HasCover == true;
    public string HeroInitials => Hero?.Initials ?? "SR";
    public string HeroSize => Hero?.SizeLabel ?? "—";
    public string HeroTier => Hero?.TierLabel ?? "LIBRE";
    private string _search = string.Empty;
    private readonly List<GameCardViewModel> _allCards = new();

    public bool HeroInstalled => Hero is not null && _services.Library.GetAll().Any(e =>
        !string.IsNullOrWhiteSpace(e.CatalogItemId) &&
        string.Equals(e.CatalogItemId, Hero.Id, StringComparison.OrdinalIgnoreCase));

    public string HeroActionText => Hero is null ? "Aucun jeu" : HeroInstalled ? "JOUER" : "INSTALLER";

    /// <summary>Sans le niveau requis, le bouton de la vedette est grisé.</summary>
    public bool HeroActionEnabled => Hero is not null && _services.Subscription.CanLaunch(Hero.RequiredTier);

    public string? HeroActionTooltip => HeroActionEnabled
        ? null
        : $"Abonnement niveau {Hero?.RequiredTier} requis : Paramètres → Abonnement";

    /// <summary>Pastille en haut à droite de la bannière (maquette : « Disponible… »).</summary>
    public string HeroAvailability => Hero is null
        ? "Catalogue vide"
        : HeroInstalled
            ? "Disponible · Prêt à jouer"
            : Hero is not null && _services.Coordinator.Records.Any(r =>
                !r.Completed && string.Equals(r.CatalogItemId, Hero.Id, StringComparison.OrdinalIgnoreCase))
                ? "Téléchargement en cours"
                : "Disponible à l'installation";

    public ICommand AccountCommand => _shell!.AccountCommand;

    public bool HasActivity => Activity.Count > 0;
    public bool HasFeatured => Featured.Count > 0;

    public void Refresh()
    {
        // Les cartes passent par la bibliothèque : sans coquille, rien à afficher.
        if (_shell is null)
            return;

        Featured.Clear();
        Cards.Clear();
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

        // Les cartes (et la résolution des visuels) ne sont construites qu'une
        // fois par rafraîchissement : la recherche ne fait que filtrer.
        _allCards.Clear();
        foreach (var item in _services.Catalog.GetAll())
            _allCards.Add(_shell.Library.CardFor(item));

        // La fiche « à venir » sort des rangées normales : elle a sa grande carte.
        Soon = _allCards.Select(c => c.Item).FirstOrDefault(i => i?.IsComingSoon == true);

        _minuteurSoon ??= CreerMinuteurSoon();
        if (Soon is not null && !_minuteurSoon.IsEnabled)
            _minuteurSoon.Start();
        else if (Soon is null && _minuteurSoon.IsEnabled)
            _minuteurSoon.Stop();

        ApplySearch();

        foreach (var item in _services.Catalog.GetFeatured())
        {
            if (item.IsComingSoon)
                continue;

            Featured.Add(BuildItem(item)!);
        }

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
        OnPropertyChanged(nameof(HeroActionEnabled));
        OnPropertyChanged(nameof(HeroActionTooltip));
        OnPropertyChanged(nameof(HeroAvailability));
        OnPropertyChanged(nameof(HasCatalog));
        OnPropertyChanged(nameof(ShowFeatured));
        OnPropertyChanged(nameof(IsSearching));
        OnPropertyChanged(nameof(ResultCount));
        OnPropertyChanged(nameof(HasRecent));
        OnPropertyChanged(nameof(HasActivity));
        OnPropertyChanged(nameof(HasFeatured));
    }

    private CatalogItemViewModel? BuildItem(string id)
    {
        var item = _services.Catalog.Get(id);
        return item is null ? null : new CatalogItemViewModel(item, _services.CatalogLinks.Get(id));
    }

    private void ApplySearch()
    {
        var query = _search.Trim();

        Cards.Clear();
        Remaining.Clear();

        // Sans recherche, l'accueil ne montre que les fiches cochées « À la une »
        // dans l'administration : une fiche non retenue reste dans la bibliothèque.
        var auMoinsUneVedette = _allCards.Any(c => c.Item?.Item?.IsFeatured == true);

        foreach (var card in _allCards)
        {
            // Une fiche annoncée n'est jamais proposée à l'installation.
            if (card.IsComingSoon)
                continue;

            if (query.Length > 0)
            {
                if (!card.Title.Contains(query, StringComparison.OrdinalIgnoreCase) &&
                    !card.Category.Contains(query, StringComparison.OrdinalIgnoreCase))
                    continue;
            }
            else if (auMoinsUneVedette && card.Item?.Item?.IsFeatured != true)
            {
                continue;
            }

            Cards.Add(card);
        }

        // Tout ce qui n'est pas dans la vedette descend dans « All games ».
        if (query.Length == 0)
        {
            foreach (var card in _allCards)
            {
                if (card.IsComingSoon)
                    continue;

                if (card.Item?.Item?.IsFeatured != true)
                    Remaining.Add(card);
            }
        }

        OnPropertyChanged(nameof(Soon));
        OnPropertyChanged(nameof(HasSoon));
        OnPropertyChanged(nameof(ShowSoon));
        OnPropertyChanged(nameof(SoonTitle));
        OnPropertyChanged(nameof(SoonCategory));
        OnPropertyChanged(nameof(SoonCover));
        OnPropertyChanged(nameof(SoonHasCover));
        OnPropertyChanged(nameof(SoonInitials));
        OnPropertyChanged(nameof(SoonDescription));
        OnPropertyChanged(nameof(SoonReleaseLabel));
        OnPropertyChanged(nameof(SoonDays));
        OnPropertyChanged(nameof(SoonHours));
        OnPropertyChanged(nameof(SoonMinutes));
        OnPropertyChanged(nameof(SoonSeconds));
        OnPropertyChanged(nameof(HasRemaining));
        OnPropertyChanged(nameof(RemainingCount));
        OnPropertyChanged(nameof(HasCatalog));
        OnPropertyChanged(nameof(ShowFeatured));
        OnPropertyChanged(nameof(IsSearching));
        OnPropertyChanged(nameof(ResultCount));
    }

    /// <summary>Commandes d'action des cartes : celles de la bibliothèque.</summary>
    public ICommand CardActionCommand => _shell!.Library.CardActionCommand;

    public ICommand OpenCardCommand => _shell!.Library.OpenCardCommand;

    private CatalogItemViewModel? BuildItem(CatalogItem item)
        => new(item, _services.CatalogLinks.Get(item.Id));
}