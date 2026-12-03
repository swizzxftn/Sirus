using System;
using System.Linq;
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

    public MainWindow(AppServices services)
    {
        InitializeComponent();

        _services = services;
        _viewModel = new MainViewModel(services);
        DataContext = _viewModel;

        ReducedMotion = _viewModel.IsReducedMotion;

        MenuButton.ToggleRequested += (_, _) => _viewModel.IsDrawerOpen = !_viewModel.IsDrawerOpen;
        _viewModel.PropertyChanged += ViewModel_PropertyChanged;
        _viewModel.PageChanged += _ => AnimatePageChange();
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
        PreviewKeyDown += MainWindow_PreviewKeyDown;

        Loaded += (_, _) =>
        {
            ApplyDrawerSelection();
            if (ShowEngineWarning || _viewModel.HasEngineWarning)
            {
                _services.Notifications.Warning("Moteur BitTorrent",
                    "Le moteur n'a pas pu démarrer. Les pages restent consultables mais les téléchargements sont indisponibles.");
            }
        };
    }

    /// <summary>La puce de compte ouvre directement les paramètres (compte, niveau, expiration).</summary>
    private void AccountChip_Click(object sender, RoutedEventArgs e)
        => _viewModel.Navigate("settings");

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
            TopLogo.PlayEntrance();
            PageHost.Opacity = 1;
            return;
        }

        TopLogo.PlayEntrance();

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
        switch (e.PropertyName)
        {
            case nameof(MainViewModel.IsDrawerOpen):
                MenuButton.IsOpen = _viewModel.IsDrawerOpen;
                if (_viewModel.IsDrawerOpen)
                    OpenDrawer();
                else
                    CloseDrawer();
                break;
            case nameof(MainViewModel.IsReducedMotion):
                ReducedMotion = _viewModel.IsReducedMotion;
                MenuButton.ReducedMotion = ReducedMotion;
                break;
        }
    }

    private void Detail_PropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(DetailViewModel.IsOpen))
            SyncDetailVisibility();
    }

    // ------------------------------------------------------------------
    // Tiroir
    // ------------------------------------------------------------------

    private void OpenDrawer()
    {
        DrawerLayer.Visibility = Visibility.Visible;
        ApplyDrawerSelection();

        if (ReducedMotion)
        {
            DrawerDim.Opacity = 1;
            DrawerShift.X = 0;
            StaggerDrawerItems(animate: false);
            return;
        }

        DrawerDim.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.25)));
        DrawerShift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(DrawerShift.X, 0, TimeSpan.FromSeconds(0.38))
        {
            EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.HoldEnd
        });
        StaggerDrawerItems(animate: true);
    }

    private void CloseDrawer()
    {
        if (ReducedMotion)
        {
            DrawerLayer.Visibility = Visibility.Collapsed;
            DrawerShift.X = -340;
            DrawerDim.Opacity = 0;
            return;
        }

        DrawerShift.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(DrawerShift.X, -340, TimeSpan.FromSeconds(0.26))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseIn },
            FillBehavior = FillBehavior.HoldEnd
        });

        var fade = new DoubleAnimation(DrawerDim.Opacity, 0, TimeSpan.FromSeconds(0.22));
        fade.Completed += (_, _) =>
        {
            DrawerLayer.Visibility = Visibility.Collapsed;
            DrawerShift.BeginAnimation(TranslateTransform.XProperty, null);
            DrawerDim.BeginAnimation(OpacityProperty, null);
            DrawerShift.X = -340;
            DrawerDim.Opacity = 0;
        };
        DrawerDim.BeginAnimation(OpacityProperty, fade);
    }

    private void StaggerDrawerItems(bool animate)
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            for (var i = 0; i < DrawerItems.Items.Count; i++)
            {
                if (DrawerItems.ItemContainerGenerator.ContainerFromIndex(i) is not ContentPresenter container)
                    continue;

                var transform = container.RenderTransform as TranslateTransform ?? new TranslateTransform();
                container.RenderTransform = transform;

                if (!animate)
                {
                    container.Opacity = 1;
                    transform.X = 0;
                    continue;
                }

                container.Opacity = 0;
                transform.X = -16;

                var delay = TimeSpan.FromSeconds(0.05 + i * 0.045);
                container.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.3))
                {
                    BeginTime = delay,
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                    FillBehavior = FillBehavior.HoldEnd
                });
                transform.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(-16, 0, TimeSpan.FromSeconds(0.42))
                {
                    BeginTime = delay,
                    EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut },
                    FillBehavior = FillBehavior.HoldEnd
                });
            }
        }), DispatcherPriority.Loaded);
    }

    private void ApplyDrawerSelection()
    {
        Dispatcher.BeginInvoke(new Action(() =>
        {
            for (var i = 0; i < DrawerItems.Items.Count; i++)
            {
                if (DrawerItems.ItemContainerGenerator.ContainerFromIndex(i) is not ContentPresenter container)
                    continue;

                if (container.DataContext is not MenuEntry entry)
                    continue;

                var button = FindVisualChild<Button>(container);
                if (button is null)
                    continue;

                var selected = entry.Key == _viewModel.CurrentPageKey;
                button.Background = selected
                    ? new SolidColorBrush(Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF))
                    : Brushes.Transparent;
                button.Foreground = selected
                    ? (Brush)FindResource("TextPrimaryBrush")
                    : (Brush)FindResource("TextSecondaryBrush");
            }
        }), DispatcherPriority.Loaded);
    }

    private void DrawerDim_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        => _viewModel.IsDrawerOpen = false;

    // ------------------------------------------------------------------
    // Page et détail
    // ------------------------------------------------------------------

    private void AnimatePageChange()
    {
        ApplyDrawerSelection();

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
            MaxGlyph.Text = "❐";
        }
        else
        {
            RootBorder.Margin = new Thickness(0);
            RootBorder.CornerRadius = new CornerRadius(14);
            MaxGlyph.Text = "☐";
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

        if (_viewModel.IsDrawerOpen)
        {
            _viewModel.IsDrawerOpen = false;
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

    private static T? FindVisualChild<T>(DependencyObject parent) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (child is T match)
                return match;

            var nested = FindVisualChild<T>(child);
            if (nested is not null)
                return nested;
        }

        return null;
    }
}