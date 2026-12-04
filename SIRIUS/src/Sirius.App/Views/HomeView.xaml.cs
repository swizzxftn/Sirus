using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Sirius.App.ViewModels;

namespace Sirius.App.Views;

public partial class HomeView : UserControl
{
    public HomeView()
    {
        InitializeComponent();
    }

    private HomeViewModel? ViewModel => DataContext as HomeViewModel;

    private void Card_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { Tag: GameCardViewModel carte })
            ViewModel?.OpenCardCommand.Execute(carte);
    }

    private void Recent_Click(object sender, MouseButtonEventArgs e)
    {
        if (sender is FrameworkElement { Tag: LibraryRowViewModel ligne })
            ViewModel?.PlayRecentCommand.Execute(ligne);
    }

    private void ClearSearch_Click(object sender, RoutedEventArgs e)
    {
        if (ViewModel is { } vm)
            vm.Search = string.Empty;
    }
}
