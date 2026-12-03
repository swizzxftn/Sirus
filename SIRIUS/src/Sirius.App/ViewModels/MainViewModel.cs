using System.Collections.ObjectModel;
using System.Windows.Input;
using Sirius.App.Services;
using Sirius.Core.Common;
using Sirius.Core.Models;

namespace Sirius.App.ViewModels;

public sealed record MenuEntry(string Key, string Label, string Glyph, string Description);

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
            new("home", "Accueil", "\uE80F", "Découvrir"),
            new("downloads", "Téléchargements", "\uE896", "Moteur en direct"),
            new("library", "Bibliothèque", "\uE8F1", "Lancer et désinstaller"),
            new("settings", "Paramètres", "\uE713", "Compte et préférences"),
            new("about", "À propos", "\uE946", "SIRIUS 1.0")
        };

        _currentPage = Home;

        NavigateCommand = new RelayCommand(parameter =>
        {
            if (parameter is string key)
                Navigate(key);
        });

        ToggleDrawerCommand = new RelayCommand(() => IsDrawerOpen = !IsDrawerOpen);
        CloseDrawerCommand = new RelayCommand(() => IsDrawerOpen = false);
        CloseDetailCommand = new RelayCommand(() => Detail.Close());

        // Une synchronisation du catalogue en ligne rafraîchit l'accueil.
        _services.Catalog.Changed += (_, _) => Home.Refresh();

        _services.Coordinator.SnapshotsUpdated += (_, snapshots) =>
        {
            DownloadSpeedText = ByteFormatter.FormatSpeed(snapshots.Sum(s => s.DownloadRate));
            UploadSpeedText = ByteFormatter.FormatSpeed(snapshots.Sum(s => s.UploadRate));
            ActiveDownloads = snapshots.Count(s => s.State is DownloadState.Downloading or DownloadState.Connecting);
            OnPropertyChanged(nameof(EngineStatusText));
        };

        _services.Coordinator.DownloadsChanged += (_, _) =>
        {
            Library.Refresh();
            if (CurrentPageKey == "home")
                Home.Refresh();
        };

        _services.Coordinator.DownloadCompleted += (_, _) => Library.Refresh();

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
    }

    public event Action<string>? PageChanged;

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
    public ICommand ToggleDrawerCommand { get; }
    public ICommand CloseDrawerCommand { get; }
    public ICommand CloseDetailCommand { get; }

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