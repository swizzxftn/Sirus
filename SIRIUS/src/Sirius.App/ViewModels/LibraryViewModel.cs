using System.Collections.ObjectModel;
using System.Linq;
using System.Windows.Input;
using Sirius.App.Services;
using Sirius.App.Views;
using Sirius.Core.Common;
using Sirius.Core.Models;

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

/// <summary>
/// Une carte de la bibliothèque : la fiche du catalogue et, si le contenu est
/// installé sur ce disque, l'entrée correspondante. La bibliothèque montre donc
/// tous les jeux publiés, avec leur état réel (installé, en cours, absent).
/// </summary>
public sealed class GameCardViewModel
{
    public CatalogItemViewModel? Item { get; init; }
    public LibraryRowViewModel? Installed { get; init; }

    public string Title => Installed?.Name ?? Item?.Title ?? "Sans titre";
    public string Category => string.IsNullOrWhiteSpace(Installed?.Category) ? Item?.Category ?? string.Empty : Installed!.Category;
    public string CoverPath => string.IsNullOrWhiteSpace(Installed?.CoverPath) ? Item?.CoverPath ?? string.Empty : Installed!.CoverPath;
    public string Initials => Installed?.Initials ?? Item?.Initials ?? "SR";
    public bool HasCover => Installed?.HasCover == true || Item?.HasCover == true;
    public string TierBadge => Installed?.TierBadge ?? Item?.TierLabel ?? "LIBRE";

    public bool IsInstalled => Installed is not null;
    public bool IsDownloading { get; init; }
    public double Progress { get; init; }

    public string SizeText => Installed?.SizeText is { Length: > 0 } taille && taille != "0 o"
        ? taille
        : Item?.SizeLabel ?? "—";

    /// <summary>Ligne d'état sous le titre : installé, en cours, ou absent.</summary>
    public string StateText => IsInstalled
        ? "INSTALLÉ"
        : IsDownloading ? "TÉLÉCHARGEMENT" : "NON INSTALLÉ";

    public string StateAccent => IsInstalled ? "#FF7CE0B0" : IsDownloading ? "#FF9FB4FF" : "#FF6F7280";

    public string ActionText => IsInstalled ? "JOUER" : IsDownloading ? "GÉRER" : "INSTALLER";

    public string ProgressText => IsDownloading ? $"{Math.Round(Progress)} %" : string.Empty;

    public bool IsMissing => !IsInstalled && !IsDownloading;
}

public sealed class LibraryViewModel : ObservableObject
{
    private readonly AppServices _services;
    private MainViewModel? _shell;
    private readonly List<GameCardViewModel> _all = new();
    private string _search = string.Empty;
    private string _filter = "all";
    private string _sort = "name";

    public LibraryViewModel(AppServices services)
    {
        _services = services;

        OpenCommand = new RelayCommand(parameter =>
        {
            if (parameter is not GameCardViewModel card)
                return;

            if (card.Installed is not null)
                _shell?.OpenLibraryItem(card.Installed);
            else if (card.Item is not null)
                _shell?.OpenDetail(card.Item);
        });

        PlayCommand = new RelayCommand(parameter =>
        {
            if (parameter is GameCardViewModel { Installed: { } row })
                _shell?.OpenLibraryItem(row);
        });

        InstallCommand = new RelayCommand(parameter =>
        {
            if (parameter is GameCardViewModel { Item: { } item })
                _shell?.OpenDetail(item);
        });

        ManageCommand = new RelayCommand(_ => _shell?.Navigate("downloads"));

        // Bouton unique des cartes : JOUER, GÉRER ou INSTALLER selon l'état réel.
        CardActionCommand = new RelayCommand(parameter =>
        {
            if (parameter is not GameCardViewModel carte)
                return;

            if (carte.IsInstalled)
                PlayCommand.Execute(carte);
            else if (carte.IsDownloading)
                ManageCommand.Execute(carte);
            else
                InstallCommand.Execute(carte);
        });

        OpenCardCommand = new RelayCommand(parameter =>
        {
            if (parameter is GameCardViewModel { Installed: { } row })
                _shell?.OpenLibraryItem(row);
            else if (parameter is GameCardViewModel { Item: { } item })
                _shell?.OpenDetail(item);
        });

        RefreshCommand = new RelayCommand(Refresh);

        RefreshFromServerCommand = new AsyncRelayCommand(async () =>
        {
            var (ok, _, message) = await _services.RefreshCatalogAsync();

            if (ok)
                _services.Notifications.Success("Catalogue actualisé", message);
            else
                _services.Notifications.Warning("Catalogue en ligne", message);
        });
        SetFilterCommand = new RelayCommand(parameter =>
        {
            if (parameter is not string filtre)
                return;

            _filter = filtre;
            Apply();
        });

        Refresh();
    }

    public void Attach(MainViewModel shell) => _shell = shell;

    public ObservableCollection<GameCardViewModel> Cards { get; } = new();

    public ICommand OpenCommand { get; }
    public ICommand PlayCommand { get; }
    public ICommand InstallCommand { get; }
    public ICommand ManageCommand { get; }
    public ICommand RefreshCommand { get; }

    /// <summary>Relit le catalogue du serveur (jeux ajoutés ou supprimés ailleurs).</summary>
    public ICommand RefreshFromServerCommand { get; }

    public ICommand CardActionCommand { get; }

    public ICommand OpenCardCommand { get; }
    public ICommand SetFilterCommand { get; }

    public string Search
    {
        get => _search;
        set
        {
            if (SetProperty(ref _search, value))
                Apply();
        }
    }

    /// <summary>Filtre courant : <c>all</c>, <c>installed</c> ou <c>missing</c>.</summary>
    public string Filter
    {
        get => _filter;
        private set
        {
            if (SetProperty(ref _filter, value))
            {
                OnPropertyChanged(nameof(IsAll));
                OnPropertyChanged(nameof(IsInstalledFilter));
                OnPropertyChanged(nameof(IsMissingFilter));
            }
        }
    }

    public bool IsAll => _filter == "all";
    public bool IsInstalledFilter => _filter == "installed";
    public bool IsMissingFilter => _filter == "missing";

    public string Sort
    {
        get => _sort;
        set
        {
            if (SetProperty(ref _sort, value))
                Apply();
        }
    }

    public bool HasItems => Cards.Count > 0;
    public bool IsEmpty => Cards.Count == 0;

    public string CountText => $"{Cards.Count} jeu(x) affiché(s) — lancement et désinstallation depuis cet écran";

    public int TotalCount => _all.Count;
    public int InstalledCount => _all.Count(c => c.IsInstalled);
    public int MissingCount => _all.Count(c => c.IsMissing);

    public string TotalText => TotalCount.ToString();
    public string InstalledText => InstalledCount.ToString();
    public string MissingText => MissingCount.ToString();

    public void Refresh()
    {
        var installed = _services.Library.GetAll();
        var cards = new List<GameCardViewModel>();
        var utilisés = new HashSet<Guid>();

        // 1. Chaque fiche du catalogue, avec l'installation correspondante.
        foreach (var item in _services.Catalog.GetAll())
        {
            var entry = installed.FirstOrDefault(e =>
                !string.IsNullOrWhiteSpace(e.CatalogItemId) &&
                string.Equals(e.CatalogItemId, item.Id, StringComparison.OrdinalIgnoreCase));

            if (entry is not null)
                utilisés.Add(entry.Id);

            var fiche = new CatalogItemViewModel(item, _services.CatalogLinks.Get(item.Id));
            cards.Add(BuildCard(fiche, entry));
        }

        // 2. Les contenus installés qui n'ont plus de fiche en ligne
        //    (fiche supprimée ou ajout manuel) restent lançables.
        foreach (var entry in installed.Where(e => !utilisés.Contains(e.Id)))
            cards.Add(new GameCardViewModel
            {
                Installed = ToRow(entry, null)
            });

        _all.Clear();
        _all.AddRange(cards);

        OnPropertyChanged(nameof(TotalCount));
        OnPropertyChanged(nameof(InstalledCount));
        OnPropertyChanged(nameof(MissingCount));
        OnPropertyChanged(nameof(TotalText));
        OnPropertyChanged(nameof(InstalledText));
        OnPropertyChanged(nameof(MissingText));

        Apply();
    }

    /// <summary>
    /// Construit une carte pour une fiche du catalogue : même état, même
    /// bouton d'action et même visuel que dans la bibliothèque. Utilisé par
    /// l'accueil pour rester strictement aligné avec la page Bibliothèque.
    /// </summary>
    public GameCardViewModel CardFor(CatalogItem item)
    {
        var entry = _services.Library.GetAll().FirstOrDefault(e =>
            !string.IsNullOrWhiteSpace(e.CatalogItemId) &&
            string.Equals(e.CatalogItemId, item.Id, StringComparison.OrdinalIgnoreCase));

        return BuildCard(new CatalogItemViewModel(item, _services.CatalogLinks.Get(item.Id)), entry);
    }

    private GameCardViewModel BuildCard(CatalogItemViewModel? item, LibraryEntry? entry)
    {
        var row = entry is null ? null : ToRow(entry, item);

        // Téléchargement en cours pour cette fiche ?
        var record = item is null
            ? null
            : _services.Coordinator.Records.FirstOrDefault(r =>
                !r.Completed &&
                !string.IsNullOrWhiteSpace(r.CatalogItemId) &&
                string.Equals(r.CatalogItemId, item.Id, StringComparison.OrdinalIgnoreCase));

        var progress = record is null || record.TotalBytes <= 0
            ? 0
            : Math.Clamp(record.DownloadedBytes * 100.0 / record.TotalBytes, 0, 100);

        return new GameCardViewModel
        {
            Item = item,
            Installed = row,
            IsDownloading = record is not null,
            Progress = progress
        };
    }

    private LibraryRowViewModel ToRow(LibraryEntry entry, CatalogItemViewModel? item)
    {
        var fiche = item is null && !string.IsNullOrWhiteSpace(entry.CatalogItemId)
            ? _services.Catalog.Get(entry.CatalogItemId!)
            : null;

        var vm = fiche is null ? item : new CatalogItemViewModel(fiche, _services.CatalogLinks.Get(fiche.Id));

        return new LibraryRowViewModel
        {
            Id = entry.Id,
            Name = entry.Name,
            SizeBytes = entry.SizeBytes,
            CompletedUtc = entry.CompletedUtc,
            Location = entry.Location,
            InfoHash = entry.InfoHash,
            ExecutablePath = ContentVault.FindLaunchExecutable(entry.Location),
            RequiredTier = vm?.RequiredTier ?? 0,
            CoverPath = ResolveCover(entry, vm),
            Category = vm?.Category ?? string.Empty
        };
    }

    private void Apply()
    {
        var recherche = _search.Trim();

        IEnumerable<GameCardViewModel> vue = _all;

        vue = _filter switch
        {
            "installed" => vue.Where(c => c.IsInstalled || c.IsDownloading),
            "missing" => vue.Where(c => c.IsMissing),
            _ => vue
        };

        if (recherche.Length > 0)
        {
            vue = vue.Where(c =>
                c.Title.Contains(recherche, StringComparison.OrdinalIgnoreCase) ||
                c.Category.Contains(recherche, StringComparison.OrdinalIgnoreCase));
        }

        vue = _sort switch
        {
            "size" => vue.OrderByDescending(c => c.Installed?.SizeBytes ?? 0),
            "status" => vue.OrderBy(c => c.StateText),
            _ => vue.OrderBy(c => c.Title, StringComparer.OrdinalIgnoreCase)
        };

        Cards.Clear();
        foreach (var carte in vue)
            Cards.Add(carte);

        OnPropertyChanged(nameof(HasItems));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(CountText));
    }

    /// <summary>Visuel d'un contenu installé (voir <see cref="CoverLookup"/>).</summary>
    public string ResolveCover(LibraryEntry entry, CatalogItemViewModel? item)
        => CoverLookup.Resolve(entry, _services.Catalog, _services.CatalogLinks);
}
