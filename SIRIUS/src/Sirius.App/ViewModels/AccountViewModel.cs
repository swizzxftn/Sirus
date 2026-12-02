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

    public void Refresh()
    {
        OnPropertyChanged(nameof(PlanLabel));
        OnPropertyChanged(nameof(IsPremium));
        OnPropertyChanged(nameof(CurrentDownloadLimitText));
        OnPropertyChanged(nameof(ReferenceBandwidthText));
        OnPropertyChanged(nameof(FreeAllowanceText));
    }
}