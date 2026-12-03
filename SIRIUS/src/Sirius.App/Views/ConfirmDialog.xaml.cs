using System.Windows;

namespace Sirius.App.Views;

/// <summary>Boîte de confirmation modale, dans le style de l'application.</summary>
public partial class ConfirmDialog : Window
{
    public ConfirmDialog(string title, string message, string confirmLabel)
    {
        InitializeComponent();

        TitleText.Text = title;
        MessageText.Text = message;
        ConfirmButton.Content = confirmLabel;
    }

    /// <summary>Affiche la confirmation et renvoie true si l'utilisateur valide.</summary>
    public static bool Ask(string title, string message, string confirmLabel = "CONFIRMER")
    {
        var owner = Application.Current?.MainWindow;

        var dialog = new ConfirmDialog(title, message, confirmLabel);

        if (owner is not null && owner.IsVisible && !ReferenceEquals(owner, dialog))
            dialog.Owner = owner;

        return dialog.ShowDialog() == true;
    }

    private void Confirm_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }

    private void Cancel_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }
}
