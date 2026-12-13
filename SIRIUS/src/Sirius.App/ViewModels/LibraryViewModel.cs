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

    public string TierBadge => TierNames.Badge(RequiredTier);

    public string LaunchHint => CanLaunch
        ? System.IO.Path.GetFileName(ExecutablePath!)
        : "Aucun programme dans ce contenu";

    public string SizeText => ByteFormatter.Format(SizeBytes);
    public string DateText => CompletedUtc.ToLocalTime().ToString("dd MMMM yyyy • HH:mm");
}

/// <summary>
/// Une carte de la bibliothèque : uniquement des contenus réellement installés
/// sur ce disque. Le catalogue complet reste sur l'accueil ; ici, on lance et on
/// désinstalle.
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

    /// <summary>Niveau d'abonnement demandé par la fiche (0 = contenu libre).</summary>
    public int RequiredTier { get; init; }

    /// <summary>
    /// Faux quand l'abonnement en cours ne couvre pas le niveau de la fiche :
    /// le bouton Installer / Jouer est alors désactivé, il ne réagit plus au clic.
    /// </summary>
    public bool IsUnlocked { get; init; } = true;

    public string? ActionTooltip => IsComingSoon
        ? Item!.ReleaseLabel
        : IsUnlocked
        ? null
        : $"Abonnement niveau {RequiredTier} requis pour installer ou jouer à ce jeu";

    public string SizeText => Installed?.SizeText is { Length: > 0 } taille && taille != "0 o"
        ? taille
        : Item?.SizeLabel ?? "—";

    /// <summary>Ligne d'état sous le titre : installé, en cours, ou absent.</summary>
    public string StateText => IsComingSoon
        ? "À VENIR"
        : IsInstalled ? "INSTALLÉ"
        : IsDownloading ? "TÉLÉCHARGEMENT" : "NON INSTALLÉ";

    public string StateAccent => IsComingSoon ? "#FFD8A657"
        : IsInstalled ? "#FF7CE0B0" : IsDownloading ? "#FF9FB4FF" : "#FF6F7280";

    /// <summary>Fiche annoncée : la carte affiche une date, pas un bouton Installer.</summary>
    public bool IsComingSoon => Item?.IsComingSoon == true;

    public string ActionText => IsComingSoon
        ? Item!.DaysLeftLabel
        : IsInstalled ? "JOUER" : IsDownloading ? "GÉRER" : "INSTALLER";

    public string ProgressText => IsDownloading ? $"{Math.Round(Progress)} %" : string.Empty;

    public bool IsMissing => !IsInstalled && !IsDownloading;
}

public sealed class LibraryViewModel : ObservableObject
{
    private readonly AppServices _services;
    private MainViewModel? _shell;
    private readonly List<GameCardViewModel> _all = new();
    private string _search = string.Empty;
    private string _sort = "recent";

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

        GoToCatalogCommand = new RelayCommand(_ => _shell?.Navigate("home"));

        RefreshFromServerCommand = new AsyncRelayCommand(async () =>
        {
            var (ok, _, message) = await _services.RefreshCatalogAsync();

            if (ok)
                _services.Notifications.Success("Catalogue actualisé", message);
            else
                _services.Notifications.Warning("Catalogue en ligne", message);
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

    /// <summary>Depuis une bibliothèque vide : retour au catalogue de l'accueil.</summary>
    public ICommand GoToCatalogCommand { get; }

    public string Search
    {
        get => _search;
        set
        {
            if (SetProperty(ref _search, value))
                Apply();
        }
    }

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

    public string CountText => Cards.Count == 0
        ? "Aucun jeu installé pour l'instant"
        : $"{Cards.Count} jeu(x) installé(s) — lancement et désinstallation depuis cet écran";

    public int InstalledCount => _all.Count;
    public string InstalledText => InstalledCount.ToString();

    /// <summary>Espace réellement occupé par les contenus installés.</summary>
    public long DiskBytes => _all.Sum(c => c.Installed?.SizeBytes ?? 0L);
    public string DiskText => ByteFormatter.Format(DiskBytes);

    public void Refresh()
    {
        var cards = new List<GameCardViewModel>();

        // Uniquement ce qui est réellement installé sur ce disque. La fiche du
        // catalogue sert à retrouver le visuel, le niveau et la catégorie.
        foreach (var entry in _services.Library.GetAll())
        {
            var fiche = string.IsNullOrWhiteSpace(entry.CatalogItemId)
                ? null
                : _services.Catalog.Get(entry.CatalogItemId!);

            var item = fiche is null
                ? null
                : new CatalogItemViewModel(fiche, _services.CatalogLinks.Get(fiche.Id));

            var row = ToRow(entry, item);
            var niveau = row.RequiredTier;

            cards.Add(new GameCardViewModel
            {
                Item = item,
                Installed = row,
                RequiredTier = niveau,
                IsUnlocked = _services.Subscription.CanLaunch(niveau)
            });
        }

        _all.Clear();
        _all.AddRange(cards);

        OnPropertyChanged(nameof(InstalledCount));
        OnPropertyChanged(nameof(InstalledText));
        OnPropertyChanged(nameof(DiskBytes));
        OnPropertyChanged(nameof(DiskText));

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

        // row.RequiredTier tient déjà compte de la fiche ET du palier mémorisé
        // à l'installation : c'est la valeur la plus fiable pour un jeu installé.
        var niveau = row?.RequiredTier ?? item?.RequiredTier ?? 0;

        return new GameCardViewModel
        {
            Item = item,
            Installed = row,
            IsDownloading = record is not null,
            Progress = progress,
            RequiredTier = niveau,
            // Une fiche annoncée n'est jamais installable, quel que soit le palier.
            IsUnlocked = item?.IsComingSoon != true && _services.Subscription.CanLaunch(niveau)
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
            RequiredTier = ResolveTier(entry, vm),
            CoverPath = ResolveCover(entry, vm),
            Category = vm?.Category ?? string.Empty
        };
    }

    /// <summary>
    /// Palier d'un contenu installé : celui de la fiche si elle est encore en
    /// ligne, sinon celui mémorisé à l'installation. Un contenu installé sans
    /// information demande au minimum Basic, jamais l'accès libre.
    /// </summary>
    private static int ResolveTier(LibraryEntry entry, CatalogItemViewModel? item)
    {
        var palier = Math.Max(item?.RequiredTier ?? 0, entry.RequiredTier);
        return palier <= 0 ? 1 : palier;
    }

    private void Apply()
    {
        var recherche = _search.Trim();

        IEnumerable<GameCardViewModel> vue = _all;

        if (recherche.Length > 0)
        {
            vue = vue.Where(c =>
                c.Title.Contains(recherche, StringComparison.OrdinalIgnoreCase) ||
                c.Category.Contains(recherche, StringComparison.OrdinalIgnoreCase));
        }

        vue = _sort switch
        {
            "name" => vue.OrderBy(c => c.Title, StringComparer.OrdinalIgnoreCase),
            "size" => vue.OrderByDescending(c => c.Installed?.SizeBytes ?? 0),
            _ => vue.OrderByDescending(c => c.Installed?.CompletedUtc ?? DateTime.MinValue)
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
