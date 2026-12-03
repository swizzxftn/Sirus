using System.Windows.Input;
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

        _services.Subscription.Changed += (_, _) => RaiseState();
    }

    /// <summary>Demande le vidage du PasswordBox (il n'est pas bindable).</summary>
    public event EventHandler? PasswordResetRequested;

    public ICommand SignInCommand { get; }
    public ICommand SignUpCommand { get; }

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
