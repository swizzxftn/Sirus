using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Sirius.App.ViewModels;

namespace Sirius.App.Views;

public partial class LibraryView : UserControl
{
    public LibraryView()
    {
        InitializeComponent();
    }

    /// <summary>Un clic sur le visuel ouvre la même fiche que le bouton d'action.</summary>
    private void Card_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { Tag: GameCardViewModel card } &&
            DataContext is LibraryViewModel library)
        {
            library.OpenCommand.Execute(card);
        }
    }

    /// <summary>Réapplique les filtres par défaut depuis l'état vide.</summary>
    private void Reset_Click(object sender, RoutedEventArgs e)
    {
        if (DataContext is not LibraryViewModel library)
            return;

        library.Search = string.Empty;
        library.Sort = "name";
        library.SetFilterCommand.Execute("all");
    }
}
