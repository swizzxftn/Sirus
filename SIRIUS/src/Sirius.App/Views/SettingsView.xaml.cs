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

    /// <summary>Le PasswordBox n'est pas bindable : la valeur est recopiée à la main.</summary>
    private void PasswordEntry_Changed(object sender, RoutedEventArgs e)
    {
        if (_viewModel is not null && sender is PasswordBox box)
            _viewModel.SubscriptionPassword = box.Password;

        // La vérification de force du mot de passe est faite côté serveur.
        _ = e;
    }

    private void ViewModel_PasswordResetRequested(object? sender, System.EventArgs e)
        => PasswordEntry.Clear();
}
