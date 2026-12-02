using System.Windows;
using System.Windows.Controls;
using Sirius.App.ViewModels;

namespace Sirius.App.Views;

public partial class SettingsView : UserControl
{
    private bool _syncing;

    public SettingsView()
    {
        InitializeComponent();

        Loaded += OnLoaded;
        KeyBox.PasswordChanged += OnKeyChanged;
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (DataContext is not SettingsViewModel viewModel)
            return;

        // La clé n'est jamais affichée en clair par défaut.
        _syncing = true;
        KeyBox.Password = viewModel.RemoteCatalogKey;
        _syncing = false;
    }

    private void OnKeyChanged(object sender, RoutedEventArgs e)
    {
        if (_syncing || DataContext is not SettingsViewModel viewModel)
            return;

        viewModel.RemoteCatalogKey = KeyBox.Password;
    }

    /// <summary>Le bouton « Afficher » révèle la clé à la demande.</summary>
    private void RevealKey_Changed(object sender, RoutedEventArgs e)
    {
        // PasswordChar = 0 affiche les caractères réels.
        KeyBox.PasswordChar = RevealKey.IsChecked == true ? '\0' : '●';
    }
}
