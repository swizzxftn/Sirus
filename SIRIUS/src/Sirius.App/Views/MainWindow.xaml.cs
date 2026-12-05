using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using Sirius.App.Animations;
using Sirius.App.Services;
using Sirius.App.ViewModels;

namespace Sirius.App.Views;

public partial class MainWindow : Window
{
    private readonly AppServices _services;
    private readonly MainViewModel _viewModel;
    private bool _detailAnimating;
    private DateTime _lastCatalogRefresh = DateTime.MinValue;
    private DateTime _lastSubscriptionRefresh = DateTime.MinValue;

    public MainWindow(AppServices services)
    {
        InitializeComponent();

        _services = services;
        _viewModel = new MainViewModel(services);
        DataContext = _viewModel;

        ReducedMotion = _viewModel.IsReducedMotion;

        _viewModel.PropertyChanged += ViewModel_PropertyChanged;
        _viewModel.PageChanged += _ => AnimatePageChange();
        _viewModel.AccountRequested += OpenAccount;
        _viewModel.Detail.PropertyChanged += Detail_PropertyChanged;
        _viewModel.Auth.PasswordResetRequested += (_, _) => AuthPassword.Clear();
        _viewModel.Auth.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(AuthViewModel.IsAppVisible) && _viewModel.Auth.IsAppVisible)
            {
                AuthPassword.Clear();
                _viewModel.Home.Refresh();
            }
        };

        _services.Notifications.Raised += Notifications_Raised;

        StateChanged += (_, _) => UpdateWindowChromeState();

        // Retour sur la fenêtre (alt-tab, sortie de veille) : le catalogue est
        // relu, avec un délai minimal pour ne pas marteler le serveur.
        Activated += async (_, _) =>
        {
            // Relecture de l'abonnement à chaque retour sur la fenêtre : un accès
            // activé depuis le site est pris en compte sans redémarrer le client.
            if (_services.Subscription.IsSignedIn &&
                DateTime.UtcNow - _lastSubscriptionRefresh > TimeSpan.FromSeconds(20))
            {
                _lastSubscriptionRefresh = DateTime.UtcNow;
                await _services.Subscription.VerifyAsync();
            }

            if (DateTime.UtcNow - _lastCatalogRefresh < TimeSpan.FromSeconds(20))
                return;

            _lastCatalogRefresh = DateTime.UtcNow;
            await _services.RefreshCatalogAsync();
        };

        // Et toutes les cinq minutes, sans attendre un retour sur la fenêtre.
        var horlogeAbonnement = new DispatcherTimer { Interval = TimeSpan.FromMinutes(5) };
        horlogeAbonnement.Tick += async (_, _) =>
        {
            if (!_services.Subscription.IsSignedIn)
                return;

            _lastSubscriptionRefresh = DateTime.UtcNow;
            await _services.Subscription.VerifyAsync();
        };
        horlogeAbonnement.Start();
        PreviewKeyDown += MainWindow_PreviewKeyDown;

        Loaded += (_, _) =>
        {
            if (ShowEngineWarning || _viewModel.HasEngineWarning)
            {
                _services.Notifications.Warning("Moteur BitTorrent",
                    "Le moteur n'a pas pu démarrer. Les pages restent consultables mais les téléchargements sont indisponibles.");
            }
        };
    }

    /// <summary>Le bloc compte de la barre latérale ouvre la modale « Compte SIRIUS ».</summary>
    private void AccountChip_Click(object sender, RoutedEventArgs e)
        => OpenAccount();

    private void AccountDim_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        => CloseAccount();

    private void AccountClose_Click(object sender, RoutedEventArgs e)
        => CloseAccount();

    private void AccountSave_Click(object sender, RoutedEventArgs e)
    {
        CloseAccount();
        _services.Notifications.Success("Compte mis à jour", "Le pseudo est enregistré sur ce PC.");
    }

    private void OpenAccount()
    {
        _viewModel.SettingsPage.RefreshAccount();
        AccountLayer.Visibility = Visibility.Visible;

        if (ReducedMotion)
        {
            AccountPanel.Opacity = 1;
            AccountScale.ScaleX = 1;
            AccountScale.ScaleY = 1;
            return;
        }

        AccountPanel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.24))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.HoldEnd
        });
        AccountScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.96, 1, TimeSpan.FromSeconds(0.34))
        {
            EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.HoldEnd
        });
        AccountScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.96, 1, TimeSpan.FromSeconds(0.34))
        {
            EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.HoldEnd
        });
    }

    private void CloseAccount()
    {
        if (AccountLayer.Visibility != Visibility.Visible)
            return;

        if (ReducedMotion)
        {
            AccountPanel.Opacity = 0;
            AccountLayer.Visibility = Visibility.Collapsed;
            return;
        }

        var fade = new DoubleAnimation(AccountPanel.Opacity, 0, TimeSpan.FromSeconds(0.16));
        fade.Completed += (_, _) =>
        {
            AccountLayer.Visibility = Visibility.Collapsed;
            AccountPanel.BeginAnimation(OpacityProperty, null);
            AccountScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
            AccountScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
            AccountPanel.Opacity = 0;
            AccountScale.ScaleX = 0.96;
            AccountScale.ScaleY = 0.96;
        };
        AccountPanel.BeginAnimation(OpacityProperty, fade);
    }

    /// <summary>Le PasswordBox n'est pas bindable : la saisie est recopiée à la main.</summary>
    private void AuthPassword_Changed(object sender, RoutedEventArgs e)
    {
        if (DataContext is MainViewModel viewModel && sender is PasswordBox box)
            viewModel.Auth.Password = box.Password;
    }

    public bool ReducedMotion { get; set; }

    public bool ShowEngineWarning { get; set; }

    public void PlayIntro()
    {
        if (ReducedMotion)
        {
            PageHost.Opacity = 1;
            return;
        }

        PageHost.Opacity = 0;
        PageShift.X = 18;
        PageHost.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.6))
        {
            BeginTime = TimeSpan.FromSeconds(0.15),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.HoldEnd
        });
        PageShift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(18, 0, TimeSpan.FromSeconds(0.7))
        {
            BeginTime = TimeSpan.FromSeconds(0.15),
            EasingFunction = new QuarticEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.HoldEnd
        });
    }

    private void ViewModel_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.IsReducedMotion))
            ReducedMotion = _viewModel.IsReducedMotion;
    }

    private void Detail_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DetailViewModel.IsOpen))
            SyncDetailVisibility();
    }

    // ------------------------------------------------------------------
    // Page et détail
    // ------------------------------------------------------------------

    private void AnimatePageChange()
    {
        if (ReducedMotion)
        {
            PageHost.Opacity = 1;
            PageShift.X = 0;
            return;
        }

        PageHost.Opacity = 0;
        PageShift.X = 26;

        PageHost.BeginAnimation(OpacityProperty, Motion.Fade(0, 1, Motion.Medium));
        PageShift.BeginAnimation(TranslateTransform.XProperty, Motion.Slide(26, 0, TimeSpan.FromSeconds(0.42)));
    }

    private void SyncDetailVisibility()
    {
        if (_detailAnimating)
            return;

        if (_viewModel.Detail.IsOpen)
        {
            _detailAnimating = false;
            DetailLayer.Visibility = Visibility.Visible;

            if (ReducedMotion)
            {
                DetailDim.Opacity = 1;
                DetailScale.ScaleX = 1;
                DetailScale.ScaleY = 1;
                DetailPanel.Opacity = 1;
                return;
            }

            DetailDim.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.28)));
            DetailPanel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.3))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.HoldEnd
            });
            DetailScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1, TimeSpan.FromSeconds(0.42))
            {
                EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.HoldEnd
            });
            DetailScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1, TimeSpan.FromSeconds(0.42))
            {
                EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.HoldEnd
            });
        }
        else
        {
            if (ReducedMotion)
            {
                DetailLayer.Visibility = Visibility.Collapsed;
                return;
            }

            _detailAnimating = true;
            var fade = new DoubleAnimation(DetailPanel.Opacity, 0, TimeSpan.FromSeconds(0.2));
            fade.Completed += (_, _) =>
            {
                DetailLayer.Visibility = Visibility.Collapsed;
                DetailPanel.BeginAnimation(OpacityProperty, null);
                DetailDim.BeginAnimation(OpacityProperty, null);
                DetailScale.BeginAnimation(ScaleTransform.ScaleXProperty, null);
                DetailScale.BeginAnimation(ScaleTransform.ScaleYProperty, null);
                DetailPanel.Opacity = 0;
                DetailDim.Opacity = 0;
                DetailScale.ScaleX = 0.94;
                DetailScale.ScaleY = 0.94;
                _detailAnimating = false;
            };
            DetailPanel.BeginAnimation(OpacityProperty, fade);
            DetailDim.BeginAnimation(OpacityProperty, new DoubleAnimation(DetailDim.Opacity, 0, TimeSpan.FromSeconds(0.2)));
        }
    }

    private void DetailDim_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        => _viewModel.Detail.Close();

    // ------------------------------------------------------------------
    // Notifications
    // ------------------------------------------------------------------

    private void Notifications_Raised(object? sender, NotificationMessage message)
    {
        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(() => Notifications_Raised(sender, message)));
            return;
        }

        while (ToastStack.Children.Count >= 4)
            ToastStack.Children.RemoveAt(0);

        var accent = message.Kind switch
        {
            NotificationKind.Success => Color.FromRgb(0x7C, 0xE0, 0xB0),
            NotificationKind.Warning => Color.FromRgb(0xE0, 0xC7, 0x7C),
            NotificationKind.Error => Color.FromRgb(0xE0, 0x8C, 0x8C),
            _ => Color.FromRgb(0xC9, 0xCF, 0xE8)
        };

        var border = new Border
        {
            Width = 344,
            Margin = new Thickness(0, 0, 0, 10),
            Padding = new Thickness(14, 12, 16, 12),
            CornerRadius = new CornerRadius(14),
            Background = new SolidColorBrush(Color.FromArgb(0xF4, 0x0D, 0x0D, 0x13)),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0xFF, 0xFF)),
            BorderThickness = new Thickness(1),
            Effect = new DropShadowEffect { BlurRadius = 26, ShadowDepth = 0, Opacity = 0.55, Color = Colors.Black },
            Opacity = 0
        };

        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        var bar = new Border
        {
            Background = new SolidColorBrush(accent),
            CornerRadius = new CornerRadius(2),
            Margin = new Thickness(0, 2, 0, 2)
        };

        var stack = new StackPanel { Margin = new Thickness(12, 0, 0, 0) };
        stack.Children.Add(new TextBlock
        {
            Text = message.Title,
            FontSize = 12.5,
            FontWeight = FontWeights.SemiBold,
            Foreground = (Brush)FindResource("TextPrimaryBrush"),
            TextWrapping = TextWrapping.Wrap
        });
        stack.Children.Add(new TextBlock
        {
            Text = message.Message,
            FontSize = 11,
            Foreground = (Brush)FindResource("TextSecondaryBrush"),
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(0, 4, 0, 0)
        });

        Grid.SetColumn(stack, 1);
        grid.Children.Add(bar);
        grid.Children.Add(stack);
        border.Child = grid;

        var transform = new TranslateTransform(28, 0);
        border.RenderTransform = transform;
        ToastStack.Children.Add(border);

        if (!ReducedMotion)
        {
            border.BeginAnimation(OpacityProperty, Motion.Fade(0, 1, Motion.Medium));
            transform.BeginAnimation(TranslateTransform.XProperty, Motion.Slide(28, 0, TimeSpan.FromSeconds(0.4)));
        }
        else
        {
            border.Opacity = 1;
            transform.X = 0;
        }

        var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(6.5) };
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            if (ToastStack.Children.Contains(border))
                ToastStack.Children.Remove(border);
        };
        timer.Start();
    }

    // ------------------------------------------------------------------
    // Fenêtre
    // ------------------------------------------------------------------

    private void UpdateWindowChromeState()
    {
        if (WindowState == WindowState.Maximized)
        {
            RootBorder.Margin = new Thickness(7);
            RootBorder.CornerRadius = new CornerRadius(0);
            MaxGlyph.Text = "\uE923";
        }
        else
        {
            RootBorder.Margin = new Thickness(0);
            RootBorder.CornerRadius = new CornerRadius(0);
            MaxGlyph.Text = "\uE922";
        }
    }

    private void Minimize_Click(object sender, RoutedEventArgs e)
        => WindowState = WindowState.Minimized;

    private void Maximize_Click(object sender, RoutedEventArgs e)
        => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void MainWindow_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Escape)
            return;

        if (AccountLayer.Visibility == Visibility.Visible)
        {
            CloseAccount();
            e.Handled = true;
        }
        else if (_viewModel.Detail.IsOpen)
        {
            _viewModel.Detail.Close();
            e.Handled = true;
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);

        _services.Notifications.Raised -= Notifications_Raised;

        // L'arrêt des services (moteur compris) est centralisé dans App.OnExit :
        // le libérer deux fois pouvait bloquer la fermeture plusieurs secondes.
        Application.Current.Shutdown();
    }
}
