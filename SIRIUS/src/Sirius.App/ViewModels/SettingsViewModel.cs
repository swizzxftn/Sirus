using System.Windows.Input;
using Sirius.App.Services;
using Sirius.Core.Common;
using Sirius.Core.Configuration;

namespace Sirius.App.ViewModels;

public sealed class SettingsViewModel : ObservableObject
{
    private readonly AppServices _services;
    private string _cacheSizeText = "—";
    private string _email = string.Empty;
    private string _password = string.Empty;
    private string? _remoteStatus;

    public SettingsViewModel(AppServices services)
    {
        _services = services;

        ChooseFolderCommand = new RelayCommand(() =>
        {
            var selected = ShellService.PickFolder(DownloadDirectory);
            if (selected is not null)
            {
                DownloadDirectory = selected;
                _services.Notifications.Success("Dossier mis à jour", selected);
            }
        });

        OpenFolderCommand = new RelayCommand(() => ShellService.OpenFolder(DownloadDirectory));

        ClearCacheCommand = new RelayCommand(() =>
        {
            try
            {
                _services.Storage.ClearCache();
                _services.Notifications.Success("Cache nettoyé", "Les caches du moteur et les métadonnées temporaires ont été supprimés.");
            }
            catch (Exception ex)
            {
                // Un fichier verrouillé par le moteur ne doit pas faire tomber l'application.
                _services.Notifications.Warning("Cache partiellement nettoyé", ex.Message);
            }

            RefreshStorage();
        });

        SyncCatalogCommand = new AsyncRelayCommand(SyncCatalogAsync);

        SubscriptionEmail = _services.Subscription.Email;

        SignInCommand = new AsyncRelayCommand(async () =>
        {
            var (ok, message) = await _services.Subscription.SignInAsync(SubscriptionEmail, SubscriptionPassword)
                .ConfigureAwait(true);

            ClearPassword();

            if (!ok)
            {
                _services.Notifications.Warning("Connexion impossible", message);
                return;
            }

            await _services.Subscription.VerifyAsync().ConfigureAwait(true);
            _services.Notifications.Success("Connecté", _services.Subscription.StatusLabel);
            RefreshAccount();
        });

        SignUpCommand = new AsyncRelayCommand(async () =>
        {
            var (ok, message) = await _services.Subscription.SignUpAsync(SubscriptionEmail, SubscriptionPassword)
                .ConfigureAwait(true);

            ClearPassword();

            if (ok)
            {
                await _services.Subscription.VerifyAsync().ConfigureAwait(true);
                _services.Notifications.Success("Compte créé", message);
            }
            else
            {
                _services.Notifications.Warning("Inscription impossible", message);
            }

            RefreshAccount();
        });

        SignOutCommand = new RelayCommand(() =>
        {
            _services.Subscription.SignOut();
            ClearPassword();
            _services.Notifications.Info("Déconnecté", "Le lancement des contenus est de nouveau verrouillé.");
            RefreshAccount();
        });

        CheckSubscriptionCommand = new AsyncRelayCommand(async () =>
        {
            await _services.Subscription.VerifyAsync().ConfigureAwait(true);
            _services.Notifications.Info("Abonnement", _services.Subscription.StatusLabel);
            RefreshAccount();
        });

        // Paiement en ligne (SumUp) : la fonction de paiement crée un checkout
        // rattaché au compte, le navigateur l'ouvre, et l'abonnement s'active
        // côté serveur dès que SumUp confirme l'encaissement.
        SubscribeCommand = new AsyncRelayCommand(async parameter =>
        {
            var level = int.TryParse(parameter?.ToString(), out var parsed) ? Math.Clamp(parsed, 1, 3) : 1;

            var checkout = await _services.Subscription.CreateCheckoutAsync(level).ConfigureAwait(true);

            if (checkout.Ok)
            {
                ShellService.OpenUrl(checkout.Url);
                _services.Notifications.Info("Paiement SumUp",
                    "La page de paiement s'ouvre dans votre navigateur. L'abonnement s'active dès la confirmation, puis « Vérifier l'abonnement » le constate.");
                return;
            }

            // Repli : lien de paiement statique SumUp enregistré côté serveur.
            var links = await _services.Subscription.PaymentLinksAsync().ConfigureAwait(true);

            if (!links.TryGetValue(level, out var url) || !Uri.TryCreate(url, UriKind.Absolute, out _))
            {
                _services.Notifications.Warning("Paiement indisponible",
                    $"Aucun moyen de paiement n'est configuré pour le niveau {level} — {checkout.Message}");
                return;
            }

            ShellService.OpenUrl(url);
            _services.Notifications.Info("Paiement SumUp",
                "La page de paiement s'ouvre dans votre navigateur. L'abonnement s'active après confirmation.");
        });

        RefreshStorage();
    }

    private async Task SyncCatalogAsync()
    {
        if (string.IsNullOrWhiteSpace(RemoteCatalogUrl))
        {
            _services.Notifications.Warning("Catalogue en ligne", "Renseignez l'URL du projet Supabase ou du fichier catalog.json.");
            return;
        }

        RemoteStatusText = "Synchronisation en cours…";

        var items = await RemoteCatalog.LoadAsync(_services.Settings.Current, _services.CatalogLinks).ConfigureAwait(true);

        if (items is null || items.Count == 0)
        {
            RemoteStatusText = "Échec : serveur injoignable, URL invalide ou catalogue vide. Le catalogue local est conservé.";
            _services.Notifications.Warning("Catalogue en ligne", "Synchronisation impossible — le catalogue local reste actif.");
            return;
        }

        _services.Catalog.Replace(items);
        RemoteStatusText = $"{items.Count} fiche(s) synchronisée(s) depuis le serveur.";
        _services.Notifications.Success("Catalogue synchronisé", $"{items.Count} fiche(s) chargée(s) depuis Supabase.");
    }

    public ICommand ChooseFolderCommand { get; }

    public ICommand SyncCatalogCommand { get; }

    public bool RemoteCatalogEnabled
    {
        get => _services.Settings.Current.RemoteCatalogEnabled;
        set
        {
            if (value == RemoteCatalogEnabled)
                return;

            _services.Settings.Update(s => s.RemoteCatalogEnabled = value);
            _remoteStatus = null;
            OnPropertyChanged();
            OnPropertyChanged(nameof(RemoteStatusText));
        }
    }

    public string RemoteCatalogUrl
    {
        get => _services.Settings.Current.RemoteCatalogUrl;
        set
        {
            var cleaned = (value ?? string.Empty).Trim();
            if (cleaned == RemoteCatalogUrl)
                return;

            _services.Settings.Update(s => s.RemoteCatalogUrl = cleaned);
            _remoteStatus = null;
            OnPropertyChanged();
            OnPropertyChanged(nameof(RemoteStatusText));
        }
    }

    public string RemoteCatalogKey
    {
        get => _services.Settings.Current.RemoteCatalogKey;
        set
        {
            var cleaned = (value ?? string.Empty).Trim();
            if (cleaned == RemoteCatalogKey)
                return;

            _services.Settings.Update(s => s.RemoteCatalogKey = cleaned);
            OnPropertyChanged();
        }
    }

    public string RemoteStatusText
    {
        get
        {
            if (_remoteStatus is not null)
                return _remoteStatus;

            if (!RemoteCatalogEnabled)
                return "Catalogue embarqué utilisé (mode hors ligne).";

            if (string.IsNullOrWhiteSpace(RemoteCatalogUrl))
                return "Aucune URL renseignée.";

            return $"Actif — {RemoteCatalog.BuildEndpoint(_services.Settings.Current)}";
        }

        private set
        {
            _remoteStatus = value;
            OnPropertyChanged();
        }
    }


    public ICommand SignInCommand { get; }
    public ICommand SignUpCommand { get; }
    public ICommand SignOutCommand { get; }
    public ICommand CheckSubscriptionCommand { get; }
    public ICommand SubscribeCommand { get; }

    /// <summary>Demande le vidage du PasswordBox (non bindable).</summary>
    public event EventHandler? PasswordResetRequested;

    public string SubscriptionEmail
    {
        get => _email;
        set => SetProperty(ref _email, value ?? string.Empty);
    }

    public string SubscriptionPassword
    {
        get => _password;
        set => _password = value ?? string.Empty;
    }

    private void ClearPassword()
    {
        _password = string.Empty;
        PasswordResetRequested?.Invoke(this, EventArgs.Empty);
    }

    public bool IsSignedIn => _services.Subscription.IsSignedIn;
    public bool IsSignedOut => !_services.Subscription.IsSignedIn;

    public string SubscriptionStatusText => _services.Subscription.StatusLabel;

    public string SubscriptionEmailText => string.IsNullOrWhiteSpace(_services.Subscription.Email)
        ? "Aucun compte connecté"
        : _services.Subscription.Email;

    public string ExpirationText
    {
        get
        {
            if (!_services.Subscription.IsSignedIn)
                return "—";

            if (!_services.Subscription.HasActive)
                return "Aucun abonnement en cours";

            var end = _services.Subscription.EndsUtc;
            return end is null
                ? "Date de fin non communiquée par le serveur"
                : $"Valable jusqu'au {end.Value.ToLocalTime():dd/MM/yyyy}";
        }
    }

    public string TierNowText => _services.Subscription.ActiveTier switch
    {
        1 => "Niveau 1 — petits jeux",
        2 => "Niveau 2 — petits et moyens jeux",
        3 => "Niveau 3 — tous les jeux",
        _ => "Aucun niveau actif"
    };

    public void RefreshAccount()
    {
        OnPropertyChanged(nameof(IsSignedIn));
        OnPropertyChanged(nameof(IsSignedOut));
        OnPropertyChanged(nameof(SubscriptionStatusText));
        OnPropertyChanged(nameof(SubscriptionEmailText));
        OnPropertyChanged(nameof(ExpirationText));
        OnPropertyChanged(nameof(TierNowText));
    }

    public ICommand OpenFolderCommand { get; }
    public ICommand ClearCacheCommand { get; }

    public string DownloadDirectory
    {
        get => _services.Settings.Current.DownloadDirectory;
        set
        {
            if (string.IsNullOrWhiteSpace(value) || value == DownloadDirectory)
                return;

            _services.Settings.Update(s => s.DownloadDirectory = value);
            OnPropertyChanged();
            _services.Notifications.Info("Dossier de téléchargement", value);
        }
    }

    public int MaxConcurrentDownloads
    {
        get => _services.Settings.Current.MaxConcurrentDownloads;
        set
        {
            if (value == MaxConcurrentDownloads)
                return;
            _services.Settings.Update(s => s.MaxConcurrentDownloads = Math.Clamp(value, 1, 10));
            OnPropertyChanged();
        }
    }

    /// <summary>Verrouille les programmes téléchargés (lancement via SIRIUS uniquement).</summary>
    public bool ProtegerExecutables
    {
        get => _services.Settings.Current.ProtegerExecutables;
        set
        {
            if (value == ProtegerExecutables)
                return;

            _services.Settings.Update(s => s.ProtegerExecutables = value);
            OnPropertyChanged();

            if (!value)
                _services.Notifications.Warning("Protection désactivée",
                    "Les programmes téléchargés peuvent de nouveau être lancés depuis l'Explorateur.");
        }
    }

    public bool StartWithWindows
    {
        get => _services.Settings.Current.StartWithWindows;
        set
        {
            if (value == StartWithWindows)
                return;
            _services.Settings.Update(s => s.StartWithWindows = value);
            try
            {
                ShellService.SetAutostart(value);
            }
            catch (Exception ex)
            {
                _services.Notifications.Warning("Démarrage automatique", ex.Message);
            }
            OnPropertyChanged();
        }
    }

    public bool AnimationsEnabled
    {
        get => _services.Settings.Current.AnimationsEnabled;
        set
        {
            if (value == AnimationsEnabled)
                return;
            _services.Settings.Update(s => s.AnimationsEnabled = value);
            OnPropertyChanged();
        }
    }

    public bool ReducedAnimations
    {
        get => _services.Settings.Current.ReducedAnimations;
        set
        {
            if (value == ReducedAnimations)
                return;
            _services.Settings.Update(s => s.ReducedAnimations = value);
            OnPropertyChanged();
        }
    }


    public string CacheSizeText { get => _cacheSizeText; private set => SetProperty(ref _cacheSizeText, value); }

    public string StorageRoot => AppPaths.Root;

    public string EngineDescription => _services.Engine.EngineDescription;

    public string ListenPortDescription => _services.Engine.GetListenPortDescription();

    public string DhtDescription => _services.Engine.GetDhtDescription();

    public void RefreshStorage()
    {
        CacheSizeText = ByteFormatter.Format(_services.Storage.GetCacheSizeBytes());
        OnPropertyChanged(nameof(StorageRoot));
        OnPropertyChanged(nameof(EngineDescription));
        OnPropertyChanged(nameof(ListenPortDescription));
        OnPropertyChanged(nameof(DhtDescription));

    }
}