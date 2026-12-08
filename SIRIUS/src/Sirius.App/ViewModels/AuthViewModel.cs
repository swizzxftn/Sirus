using System.Windows.Input;
using Sirius.Core.Models;
using Sirius.App.Services;
using Sirius.Core.Common;

namespace Sirius.App.ViewModels;

/// <summary>
/// Page d'authentification plein écran : rien du catalogue n'est visible tant
/// que l'utilisateur n'est pas connecté. Une fois connecté, il voit tous les
/// jeux ; l'abonnement ne conditionne ensuite que l'installation et le lancement.
/// </summary>
public sealed class AuthViewModel : ObservableObject
{
    private readonly AppServices _services;
    private string _email = string.Empty;
    private string _password = string.Empty;
    private string _message = "Connectez-vous pour accéder à votre bibliothèque.";
    private bool _isBusy;

    public AuthViewModel(AppServices services)
    {
        _services = services;
        _email = services.Subscription.Email;

        SignInCommand = new AsyncRelayCommand(async () =>
        {
            if (IsBusy)
                return;

            IsBusy = true;
            Message = "Connexion en cours…";

            var (ok, text) = await _services.Subscription.SignInAsync(Email, Password).ConfigureAwait(true);

            Password = string.Empty;
            PasswordResetRequested?.Invoke(this, EventArgs.Empty);
            IsBusy = false;

            if (!ok)
            {
                Message = text;
                return;
            }

            await _services.Subscription.VerifyAsync().ConfigureAwait(true);
            Message = _services.Subscription.StatusLabel;
            RaiseState();
        });

        SignUpCommand = new AsyncRelayCommand(async () =>
        {
            if (IsBusy)
                return;

            IsBusy = true;
            Message = "Création du compte…";

            var (ok, text) = await _services.Subscription.SignUpAsync(Email, Password).ConfigureAwait(true);

            Password = string.Empty;
            PasswordResetRequested?.Invoke(this, EventArgs.Empty);
            IsBusy = false;

            Message = text;

            if (ok)
                await _services.Subscription.VerifyAsync().ConfigureAwait(true);

            RaiseState();
        });

        QrCommand = new AsyncRelayCommand(async () => await BasculerQrAsync().ConfigureAwait(true));
        QrCancelCommand = new AsyncRelayCommand(() =>
        {
            AnnulerQr();
            return Task.CompletedTask;
        });

        _services.Subscription.Changed += (_, _) => RaiseState();
    }

    /// <summary>Demande le vidage du PasswordBox (il n'est pas bindable).</summary>
    public event EventHandler? PasswordResetRequested;

    public ICommand SignInCommand { get; }
    public ICommand SignUpCommand { get; }
    public ICommand QrCommand { get; }
    public ICommand QrCancelCommand { get; }

    public string Email
    {
        get => _email;
        set => SetProperty(ref _email, value ?? string.Empty);
    }

    public string Password
    {
        get => _password;
        set => SetProperty(ref _password, value ?? string.Empty);
    }

    public string Message
    {
        get => _message;
        private set => SetProperty(ref _message, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set => SetProperty(ref _isBusy, value);
    }

    // ------------------------------------------------------------------
    //  Connexion par QR code : le téléphone autorise ce PC.
    // ------------------------------------------------------------------
    private bool _qrVisible;
    private string _qrStatus = string.Empty;
    private string _qrLien = string.Empty;
    private System.Windows.Media.ImageSource? _qrImage;
    private CancellationTokenSource? _qrAnnulation;

    public bool QrVisible
    {
        get => _qrVisible;
        private set => SetProperty(ref _qrVisible, value);
    }

    public string QrStatus
    {
        get => _qrStatus;
        private set => SetProperty(ref _qrStatus, value);
    }

    /// <summary>Lien de secours, affiché si l'image du QR ne peut pas être chargée.</summary>
    public string QrLien
    {
        get => _qrLien;
        private set => SetProperty(ref _qrLien, value);
    }

    public System.Windows.Media.ImageSource? QrImage
    {
        get => _qrImage;
        private set => SetProperty(ref _qrImage, value);
    }

    private async Task BasculerQrAsync()
    {
        if (QrVisible)
        {
            AnnulerQr();
            return;
        }

        QrVisible = true;
        QrImage = null;
        QrLien = string.Empty;
        QrStatus = "Préparation du code…";
        Message = "Connexion par QR code.";

        var (ok, code, texte) = await _services.Subscription.StartQrRequestAsync().ConfigureAwait(true);

        if (!ok)
        {
            QrStatus = texte;
            QrVisible = false;
            Message = texte;
            return;
        }

        QrLien = $"{SiriusCloud.Site}/mobile.html#pair={code}";
        QrImage = ChargerImageQr(QrLien);
        QrStatus = texte;

        var annulation = new CancellationTokenSource();
        _qrAnnulation = annulation;

        var (reussi, message) = await _services.Subscription
            .WaitQrSessionAsync(code, texteAttente => SurFilUi(() => QrStatus = texteAttente), annulation.Token)
            .ConfigureAwait(true);

        QrVisible = false;
        QrImage = null;
        Message = message;

        if (reussi)
        {
            await _services.Subscription.VerifyAsync().ConfigureAwait(true);
            RaiseState();
        }
    }

    private void AnnulerQr()
    {
        try { _qrAnnulation?.Cancel(); } catch { }
        _qrAnnulation = null;

        QrVisible = false;
        QrImage = null;
        QrStatus = string.Empty;
        Message = "Connexion annulée. Vous pouvez réessayer.";

        _ = _services.Subscription.CancelQrRequestAsync();
    }

    /// <summary>
    /// L'image du QR est produite par le même service que sur le site : elle ne
    /// contient qu'un lien court, jamais de jeton.
    /// </summary>
    private static System.Windows.Media.ImageSource? ChargerImageQr(string lien)
    {
        try
        {
            var adresse = "https://api.qrserver.com/v1/create-qr-code/?size=260x260&margin=0&data=" +
                          Uri.EscapeDataString(lien);

            var image = new System.Windows.Media.Imaging.BitmapImage();
            image.BeginInit();
            image.UriSource = new Uri(adresse, UriKind.Absolute);
            image.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            image.EndInit();
            return image;
        }
        catch
        {
            return null;
        }
    }

    private static void SurFilUi(Action action)
    {
        var application = System.Windows.Application.Current;
        if (application is null)
            return;

        if (application.Dispatcher.CheckAccess())
            action();
        else
            application.Dispatcher.BeginInvoke(action);
    }

    /// <summary>Vrai quand la page d'authentification doit masquer l'application.</summary>
    public bool IsGateVisible => !_services.Subscription.IsSignedIn;

    public bool IsAppVisible => _services.Subscription.IsSignedIn;

    public void RaiseState()
    {
        OnPropertyChanged(nameof(IsGateVisible));
        OnPropertyChanged(nameof(IsAppVisible));
        Message = _services.Subscription.StatusLabel;
    }
}
