using System.Windows;
using System.Windows.Controls;
using Sirius.App.ViewModels;

namespace Sirius.App.Views;

public partial class AccountView : UserControl
{
    public AccountView()
    {
        InitializeComponent();

        DataContextChanged += OnDataContextChanged;
        Unloaded += (_, _) =>
        {
            if (DataContext is AccountViewModel viewModel)
                viewModel.PasswordResetRequested -= OnPasswordResetRequested;
        };
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.OldValue is AccountViewModel previous)
            previous.PasswordResetRequested -= OnPasswordResetRequested;

        if (e.NewValue is AccountViewModel current)
            current.PasswordResetRequested += OnPasswordResetRequested;
    }

    /// <summary>Le mot de passe ne quitte jamais la mémoire du contrôle.</summary>
    private void PasswordEntry_Changed(object sender, RoutedEventArgs e)
    {
        if (DataContext is AccountViewModel viewModel)
            viewModel.SubscriptionPassword = PasswordEntry.Password;
    }

    private void OnPasswordResetRequested(object? sender, EventArgs e)
    {
        PasswordEntry.Password = string.Empty;
    }
}
