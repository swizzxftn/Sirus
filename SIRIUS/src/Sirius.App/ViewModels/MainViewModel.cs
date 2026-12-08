using System.Collections.ObjectModel;
using System.Windows.Input;
using Sirius.App.Services;
using Sirius.Core.Common;
using Sirius.Core.Models;

namespace Sirius.App.ViewModels;

public sealed class MenuEntry : ObservableObject
{
    private bool _isActive;
    private string _badge = string.Empty;

    public MenuEntry(string key, string label, string iconData, string description)
    {
        Key = key;
        Label = label;
        IconData = iconData;
        Description = description;
    }

    public string Key { get; }
    public string Label { get; }
    /// <summary>Tracé SVG (viewBox 24) repris de la maquette HTML.</summary>
    public string IconData { get; }
    public string Description { get; }

    public bool IsActive { get => _isActive; set => SetProperty(ref _isActive, value); }

    public string Badge { get => _badge; set { if (SetProperty(ref _badge, value)) OnPropertyChanged(nameof(HasBadge)); } }

    public bool HasBadge => _badge.Length > 0;
}

public sealed class MainViewModel : ObservableObject
{
    private readonly AppServices _services;
    private object _currentPage;
    private string _currentPageKey = "home";
    private bool _isDrawerOpen;
    private string _downloadSpeedText = "0 o/s";
    private string _uploadSpeedText = "0 o/s";
    private int _activeDownloads;

    public MainViewModel(AppServices services)
    {
        _services = services;

        Home = new HomeViewModel(services);
        Downloads = new DownloadsViewModel(services);
        Library = new LibraryViewModel(services);
        Auth = new AuthViewModel(services);
        SettingsPage = new SettingsViewModel(services);
        About = new AboutViewModel(services);
        Detail = new DetailViewModel(services);

        Home.Attach(this);
        Library.Attach(this);
        Detail.Attach(this);

        Menu = new ObservableCollection<MenuEntry>
        {
            // Glyphes système (Segoe Fluent Icons) : maison de l'accueil,
            // flèche de téléchargement, bibliothèque, contact, engrenage, info.
            new("home", "HOME",
                "M3 10.5 12 3l9 7.5 M5 9.5V21h14V9.5 M9.5 21v-6h5v6",
                "Accueil"),
            new("downloads", "TÉLÉCHARGEMENTS",
                "M12 3v11 M7 10l5 5 5-5 M4 17v2.5A1.5 1.5 0 0 0 5.5 21h13a1.5 1.5 0 0 0 1.5-1.5V17",
                "Moteur en direct"),
            new("library", "BIBLIOTHÈQUE",
                "M3.5 3.5h7v7h-7z M13.5 3.5h7v7h-7z M3.5 13.5h7v7h-7z M13.5 13.5h7v7h-7z",
                "Lancer et désinstaller"),
            new("settings", "PARAMÈTRES",
                "M4 7h10 M14.4 7a2.6 2.6 0 1 0 5.2 0 2.6 2.6 0 0 0-5.2 0Z M20 17H10 M4.4 17a2.6 2.6 0 1 0 5.2 0 2.6 2.6 0 0 0-5.2 0Z",
                "Compte et préférences")
        };

        _currentPage = Home;
        Menu[0].IsActive = true;

        NavigateCommand = new RelayCommand(parameter =>
        {
            if (parameter is string key)
                Navigate(key);
        });

        ToggleDrawerCommand = new RelayCommand(() => IsDrawerOpen = !IsDrawerOpen);
        CloseDrawerCommand = new RelayCommand(() => IsDrawerOpen = false);
        CloseDetailCommand = new RelayCommand(() => Detail.Close());
        AccountCommand = new RelayCommand(() => AccountRequested?.Invoke());

        RefreshCatalogCommand = new AsyncRelayCommand(async () =>
        {
            var (ok, _, message) = await _services.RefreshCatalogAsync();

            if (ok)
                _services.Notifications.Success("Catalogue actualisé", message);
            else
                _services.Notifications.Warning("Catalogue en ligne", message);
        });

        // Le catalogue en ligne est relu toutes les minutes : un jeu publié ou
        // supprimé dans SIRIUSAdmin apparaît/disparaît sans redémarrer le client.
        var veille = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(60)
        };

        veille.Tick += async (_, _) => await _services.RefreshCatalogAsync();
        veille.Start();

        // Une synchronisation du catalogue en ligne rafraîchit l'accueil.
        _services.Catalog.Changed += (_, _) =>
        {
            Home.Refresh();
            Library.Refresh();
        };

        // Connexion, déconnexion, vérification d'abonnement : les niveaux
        // autorisés changent, donc les boutons Installer / Jouer aussi.
        _services.Subscription.Changed += (_, _) =>
            System.Windows.Application.Current?.Dispatcher.BeginInvoke(new Action(() =>
            {
                OnPropertyChanged(nameof(UserCaption));
                OnPropertyChanged(nameof(UserName));
                Home.Refresh();
                Library.Refresh();
            }));

        _services.Coordinator.SnapshotsUpdated += (_, snapshots) =>
        {
            DownloadSpeedText = ByteFormatter.FormatSpeed(snapshots.Sum(s => s.DownloadRate));
            UploadSpeedText = ByteFormatter.FormatSpeed(snapshots.Sum(s => s.UploadRate));
            ActiveDownloads = snapshots.Count(s => s.State is DownloadState.Downloading or DownloadState.Connecting);
            OnPropertyChanged(nameof(EngineStatusText));
            UpdateBadge();
        };

        _services.Coordinator.DownloadsChanged += (_, _) =>
        {
            Library.Refresh();
            if (CurrentPageKey == "home")
                Home.Refresh();
        };

        _services.Coordinator.DownloadCompleted += (_, _) => Library.Refresh();

        // Mise à jour automatique : on reflète l'état dans le bandeau.
        _services.Update.Changed += (_, _) => RafraichirMiseAJour();

        RestartForUpdateCommand = new RelayCommand(() =>
        {
            _services.Update.InstallerEtRedemarrer();
            System.Windows.Application.Current?.Shutdown();
        });

        _services.Settings.SettingsChanged += (_, _) =>
        {
            OnPropertyChanged(nameof(IsReducedMotion));
            SettingsPage.RefreshAccount();
            SettingsPage.RefreshStorage();
        };

        // Connexion / déconnexion : la page d'authentification prend ou rend
        // la main sur toute la surface de l'application.
        _services.Subscription.Changed += (_, _) =>
        {
            Auth.RaiseState();
            OnPropertyChanged(nameof(AccountChipText));
            OnPropertyChanged(nameof(AccountChipActive));
            SettingsPage.RefreshAccount();
            Library.Refresh();
            Home.Refresh();
        };

        Library.Refresh();
        Home.Refresh();
        UpdateBadge();
        RafraichirMiseAJour();

        // Horloge : rafraîchie chaque demi-minute, sans bloquer l'interface.
        var horloge = new System.Windows.Threading.DispatcherTimer
        {
            Interval = TimeSpan.FromSeconds(30)
        };

        horloge.Tick += (_, _) =>
        {
            OnPropertyChanged(nameof(ClockTime));
            OnPropertyChanged(nameof(ClockDate));
        };

        horloge.Start();
    }

    public event Action<string>? PageChanged;

    /// <summary>Demande d'ouverture de la modale « Compte » (gérée par la fenêtre).</summary>
    public event Action? AccountRequested;

    // ------------------------------------------------------------------
    // Mise à jour automatique
    // ------------------------------------------------------------------

    /// <summary>Vrai dès qu'un téléchargement de mise à jour est en cours ou prêt.</summary>
    public bool UpdateVisible => _services.Update.Phase is UpdatePhase.Telechargement or UpdatePhase.Prete;

    public bool UpdateReady => _services.Update.Phase == UpdatePhase.Prete;

    public string UpdateTitle => _services.Update.Phase switch
    {
        UpdatePhase.Telechargement => $"Mise à jour {_services.Update.VersionDisponible} — téléchargement",
        UpdatePhase.Prete => $"Mise à jour {_services.Update.VersionDisponible} prête",
        _ => string.Empty
    };

    public string UpdateDetail => _services.Update.Phase switch
    {
        UpdatePhase.Telechargement => $"{(int)(_services.Update.Progression * 100)} % — vous pouvez continuer à jouer",
        UpdatePhase.Prete => "Elle s’installera quand vous fermerez SIRIUS",
        _ => string.Empty
    };

    public double UpdateProgress => _services.Update.Progression * 100;

    private void RafraichirMiseAJour()
    {
        OnPropertyChanged(nameof(UpdateVisible));
        OnPropertyChanged(nameof(UpdateReady));
        OnPropertyChanged(nameof(UpdateTitle));
        OnPropertyChanged(nameof(UpdateDetail));
        OnPropertyChanged(nameof(UpdateProgress));
    }

    /// <summary>Compteur affiché à côté de « Téléchargements » dans la barre latérale.</summary>
    private void UpdateBadge()
    {
        var entree = Menu.FirstOrDefault(m => m.Key == "downloads");
        if (entree is null)
            return;

        var actifs = _services.Coordinator.Records.Count(r => !r.Completed);
        entree.Badge = actifs > 0 ? actifs.ToString() : string.Empty;
    }

    /// <summary>Horloge de la barre latérale.</summary>
    public string ClockTime => DateTime.Now.ToString("HH:mm");

    public string ClockDate =>
        DateTime.Now.ToString("ddd d MMM", new System.Globalization.CultureInfo("fr-FR"));

    public string UserName => _services.Subscription.IsSignedIn
        ? _services.Subscription.Email ?? "Mon compte"
        : "Invité";

    public string UserCaption
    {
        get
        {
            if (!_services.Subscription.IsSignedIn)
                return "Non connecté · cliquez ici";

            var palier = _services.Subscription.ActiveTier;

            return palier > 0
                ? $"Abonnement {TierNames.Short(palier)} — connecté"
                : "Connecté — aucun abonnement actif";
        }
    }

    public AppServices Services => _services;

    public HomeViewModel Home { get; }
    public DownloadsViewModel Downloads { get; }
    public LibraryViewModel Library { get; }
    public AuthViewModel Auth { get; }
    public SettingsViewModel SettingsPage { get; }
    public AboutViewModel About { get; }
    public DetailViewModel Detail { get; }

    public ObservableCollection<MenuEntry> Menu { get; }

    public object CurrentPage { get => _currentPage; private set => SetProperty(ref _currentPage, value); }

    public string CurrentPageKey { get => _currentPageKey; private set => SetProperty(ref _currentPageKey, value); }

    public bool IsDrawerOpen { get => _isDrawerOpen; set => SetProperty(ref _isDrawerOpen, value); }

    public bool IsReducedMotion => _services.Settings.Current.ReducedAnimations || !_services.Settings.Current.AnimationsEnabled;

    public bool HasEngineWarning { get; set; }

    public string DownloadSpeedText { get => _downloadSpeedText; private set => SetProperty(ref _downloadSpeedText, value); }
    public string UploadSpeedText { get => _uploadSpeedText; private set => SetProperty(ref _uploadSpeedText, value); }
    public int ActiveDownloads { get => _activeDownloads; private set => SetProperty(ref _activeDownloads, value); }

    public string EngineStatusText => _services.Engine.IsReady ? "MOTEUR ACTIF" : "MOTEUR INDISPONIBLE";

    /// <summary>Puce de la barre supérieure : état du compte en un mot.</summary>
    public string AccountChipText
    {
        get
        {
            if (!_services.Subscription.IsSignedIn)
                return "NON CONNECTÉ";

            return _services.Subscription.ActiveTier switch
            {
                1 => "NIVEAU 1",
                2 => "NIVEAU 2",
                3 => "NIVEAU 3",
                _ => "SANS ABONNEMENT"
            };
        }
    }

    public bool AccountChipActive => _services.Subscription.HasActive;

    public ICommand NavigateCommand { get; }

    public ICommand AccountCommand { get; }

    public ICommand RefreshCatalogCommand { get; }
    public ICommand ToggleDrawerCommand { get; }
    public ICommand CloseDrawerCommand { get; }
    public ICommand CloseDetailCommand { get; }

    /// <summary>Installe la mise à jour téléchargée et relance SIRIUS.</summary>
    public ICommand RestartForUpdateCommand { get; }

    public void Navigate(string key)
    {
        if (key == CurrentPageKey && key != "home")
        {
            IsDrawerOpen = false;
            return;
        }

        switch (key)
        {
            case "home":
                Home.Refresh();
                CurrentPage = Home;
                break;
            case "downloads":
                Downloads.SyncFromRecords();
                CurrentPage = Downloads;
                break;
            case "library":
                Library.Refresh();
                CurrentPage = Library;
                break;
            case "settings":
                SettingsPage.RefreshStorage();
                CurrentPage = SettingsPage;
                break;
            case "about":
                CurrentPage = About;
                break;
            default:
                return;
        }

        CurrentPageKey = key;
        IsDrawerOpen = false;

        foreach (var entree in Menu)
            entree.IsActive = entree.Key == key;

        PageChanged?.Invoke(key);
    }

    public void OpenDetail(CatalogItemViewModel item)
    {
        Detail.Open(item);
    }

    /// <summary>Fiche d'un contenu installé : JOUER + DÉSINSTALLER.</summary>
    public void OpenLibraryItem(LibraryRowViewModel row)
    {
        Detail.OpenLibrary(row);
    }
}