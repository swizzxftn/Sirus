using System.Windows;
using System.Windows.Controls;
using Sirius.App.ViewModels;

namespace Sirius.App.Views;

public partial class SettingsView : UserControl
{
    public SettingsView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Attach();
        Unloaded += (_, _) => Detach();
    }

    private SettingsViewModel? _viewModel;

    private void Attach()
    {
        Detach();

        if (DataContext is not SettingsViewModel viewModel)
            return;

        _viewModel = viewModel;
        _viewModel.PasswordResetRequested += ViewModel_PasswordResetRequested;
    }

    private void Detach()
    {
        if (_viewModel is null)
            return;

        _viewModel.PasswordResetRequested -= ViewModel_PasswordResetRequested;
        _viewModel = null;
    }

    /// <summary>
    /// Le mot de passe n'est plus saisi ici : la connexion passe par l'écran
    /// d'accès (AuthGate) et le compte par la modale « Compte SIRUS ».
    /// </summary>
    private void ViewModel_PasswordResetRequested(object? sender, System.EventArgs e)
    {
        _ = e;
    }
}
