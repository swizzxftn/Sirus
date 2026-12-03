using System.Windows.Input;
using Sirius.App.Services;
using Sirius.Core.Common;
using Sirius.Core.Models;

namespace Sirius.App.ViewModels;

public sealed class AccountViewModel : ObservableObject
{
    private readonly AppServices _services;
    private bool _showPremiumDetails;

    public AccountViewModel(AppServices services)
    {
        _services = services;

        SignInCommand = new AsyncRelayCommand(async () =>
        {
            var (ok, message) = await _services.Subscription.SignInAsync(SubscriptionEmail, SubscriptionPassword)
                .ConfigureAwait(true);

            SubscriptionPassword = string.Empty;
            PasswordResetRequested?.Invoke(this, EventArgs.Empty);

            if (ok)
                _services.Notifications.Success("Compte connecté", message);
            else
                _services.Notifications.Warning("Connexion impossible", message);

            Refresh();
        });

        SignOutCommand = new RelayCommand(() =>
        {
            _services.Subscription.SignOut();
            SubscriptionEmail = string.Empty;
            SubscriptionPassword = string.Empty;
            PasswordResetRequested?.Invoke(this, EventArgs.Empty);
            _services.Notifications.Info("Déconnecté", "Le lancement des contenus est de nouveau verrouillé.");
            Refresh();
        });

        SignUpCommand = new AsyncRelayCommand(async () =>
        {
            var (ok, message) = await _services.Subscription.SignUpAsync(SubscriptionEmail, SubscriptionPassword)
                .ConfigureAwait(true);

            SubscriptionPassword = string.Empty;
            PasswordResetRequested?.Invoke(this, EventArgs.Empty);

            if (ok)
                _services.Notifications.Success("Compte créé", message);
            else
                _services.Notifications.Warning("Inscription impossible", message);

            Refresh();
        });

        SubscribeCommand = new AsyncRelayCommand(async parameter =>
        {
            var level = int.TryParse(parameter?.ToString(), out var parsed) ? Math.Clamp(parsed, 1, 3) : 1;

            var links = await _services.Subscription.PaymentLinksAsync().ConfigureAwait(true);

            if (!links.TryGetValue(level, out var url) || !Uri.TryCreate(url, UriKind.Absolute, out _))
            {
                _services.Notifications.Warning("Paiement indisponible",
                    $"Aucun lien de paiement n'est encore configuré pour le niveau {level}.");
                return;
            }

            ShellService.OpenUrl(url);
            _services.Notifications.Info("Paiement",
                "La page de paiement s'ouvre dans votre navigateur. Votre abonnement s'active dès la confirmation.");
        });

        CheckSubscriptionCommand = new AsyncRelayCommand(async () =>
        {
            var active = await _services.Subscription.VerifyAsync().ConfigureAwait(true);
            _services.Notifications.Info(active ? "Abonnement actif" : "Abonnement inactif",
                active ? "Le lancement des contenus est autorisé." : "Aucun abonnement valide pour ce compte.");
            Refresh();
        });

        PremiumCommand = new RelayCommand(() =>
        {
            ShowPremiumDetails = !ShowPremiumDetails;
            if (ShowPremiumDetails)
            {
                _services.Notifications.Info("SIRIUS Premium",
                    "Présentation uniquement : aucun paiement, abonnement ou statut Premium n'est activé dans cette version.");
            }
        });
    }

    public AccountStatus Status => _services.Account.Current;

    public string DisplayName => Status.DisplayName;
    public string PlanLabel => Status.PlanLabel;
    public string Initials => "S";
    public bool IsPremium => Status.IsPremium;

    public bool ShowPremiumDetails
    {
        get => _showPremiumDetails;
        private set => SetProperty(ref _showPremiumDetails, value);
    }

    public string ReferenceBandwidthText => ByteFormatter.FormatSpeed(_services.SpeedLimit.ReferenceBytesPerSecond);

    public string FreeAllowanceText => $"{_services.Settings.Current.FreeBandwidthPercent} % du débit de référence";

    public string CurrentDownloadLimitText => _services.SpeedLimit.DescribeDownloadLimit();

    public string PremiumDescription =>
        "Sirius Free limite les téléchargements à un pourcentage configurable du débit utilisable. " +
        "Sirius Premium supprimerait cette limitation artificielle et utiliserait la capacité réelle de votre connexion.";

    public string LegalNote =>
        "Aucune inscription, aucun compte en ligne, aucun paiement et aucun statut Premium simulé. " +
        "Le plan affiché est toujours Sirius Free dans cette version.";

    public ICommand PremiumCommand { get; }
    public ICommand SignInCommand { get; }
    public ICommand SignOutCommand { get; }
    public ICommand CheckSubscriptionCommand { get; }
    public ICommand SignUpCommand { get; }
    public ICommand SubscribeCommand { get; }

    public string TierNowText => _services.Subscription.ActiveTier switch
    {
        1 => "Niveau 1 — petits jeux",
        2 => "Niveau 2 — petits et moyens jeux",
        3 => "Niveau 3 — tous les jeux",
        _ => "Aucun niveau actif"
    };

    /// <summary>Demande la remise à zéro du champ mot de passe (jamais stocké).</summary>
    public event EventHandler? PasswordResetRequested;

    public string SubscriptionEmail
    {
        get => _services.Settings.Current.SubscriptionEmail;
        set
        {
            if (value == SubscriptionEmail)
                return;

            _services.Settings.Update(s => s.SubscriptionEmail = value ?? string.Empty);
            OnPropertyChanged();
            OnPropertyChanged(nameof(CanSubmit));
        }
    }

    /// <summary>Mot de passe en mémoire uniquement, jamais écrit sur le disque.</summary>
    public string SubscriptionPassword { get; set; } = string.Empty;

    public bool CanSubmit
        => !string.IsNullOrWhiteSpace(SubscriptionEmail) && !string.IsNullOrWhiteSpace(SubscriptionPassword);

    public bool IsSignedIn => _services.Subscription.IsSignedIn;

    public bool IsSignedOut => !IsSignedIn;

    public string SubscriptionStatusText => _services.Subscription.StatusLabel;

    public string SubscriptionStateText => _services.Subscription.HasActive
        ? "Abonnement en cours de validité : les contenus téléchargés peuvent être lancés depuis la Bibliothèque."
        : "Sans abonnement actif, les programmes téléchargés ne peuvent pas être lancés — ni depuis l'Explorateur, ni depuis SIRIUS.";

    public void Refresh()
    {
        OnPropertyChanged(nameof(IsSignedIn));
        OnPropertyChanged(nameof(IsSignedOut));
        OnPropertyChanged(nameof(SubscriptionStatusText));
        OnPropertyChanged(nameof(TierNowText));
        OnPropertyChanged(nameof(SubscriptionStateText));
        OnPropertyChanged(nameof(SubscriptionEmail));
        OnPropertyChanged(nameof(CanSubmit));
        OnPropertyChanged(nameof(PlanLabel));
        OnPropertyChanged(nameof(IsPremium));
        OnPropertyChanged(nameof(CurrentDownloadLimitText));
        OnPropertyChanged(nameof(ReferenceBandwidthText));
        OnPropertyChanged(nameof(FreeAllowanceText));
    }
}