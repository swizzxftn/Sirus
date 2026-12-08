using System.Windows;
using System.Windows.Media.Animation;
using Sirius.App.Services;
using Sirius.Core.Models;

namespace Sirius.App.Views;

public partial class StartupWindow : Window
{
    private AppServices? _services;
    private bool _started;
    private readonly TaskCompletionSource _entrance = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public StartupWindow()
    {
        InitializeComponent();

        _services = AppServices.Create();
        App.Services = _services;
        ReducedMotion = _services.Settings.Current.ReducedAnimations || !_services.Settings.Current.AnimationsEnabled;

        Loaded += OnLoaded;
        Closing += (_, e) =>
        {
            if (!_started)
                return;

            if (Application.Current.MainWindow == this)
                Application.Current.Shutdown();
        };
    }

    public bool ReducedMotion { get; set; }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        if (_started)
            return;

        _started = true;
        PlayIntroAnimation();
    }

    private void PlayIntroAnimation()
    {
        if (ReducedMotion)
        {
            LogoEntrance.X = 0;
            TitleText.Opacity = 1;
            SloganText.Opacity = 1;
            LogoImage.Opacity = 1;
            _entrance.TrySetResult();
            return;
        }

        // Le bloc logo traverse la fenêtre de la droite vers la gauche.
        LogoEntrance.X = 470;
        var travel = new DoubleAnimation(470, 0, TimeSpan.FromSeconds(0.95))
        {
            EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.HoldEnd
        };
        LogoEntrance.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, travel);

        PlayLogoEntrance();

        TitleText.Opacity = 0;
        var titleFade = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.5))
        {
            BeginTime = TimeSpan.FromSeconds(0.3),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.HoldEnd
        };
        TitleText.BeginAnimation(OpacityProperty, titleFade);

        SloganText.Opacity = 0;
        var sloganFade = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.55))
        {
            BeginTime = TimeSpan.FromSeconds(0.5),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.HoldEnd
        };
        SloganText.BeginAnimation(OpacityProperty, sloganFade);
    }

    /// <summary>Le logo apparaît en fondu, avec un très léger zoom.</summary>
    private void PlayLogoEntrance()
    {
        LogoImage.Opacity = 0;

        var fondu = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.7))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.HoldEnd
        };
        fondu.Completed += (_, _) => _entrance.TrySetResult();

        var zoom = new DoubleAnimation(0.92, 1, TimeSpan.FromSeconds(0.95))
        {
            EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.HoldEnd
        };

        LogoImage.BeginAnimation(OpacityProperty, fondu);
        LogoScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleXProperty, zoom);
        LogoScale.BeginAnimation(System.Windows.Media.ScaleTransform.ScaleYProperty, zoom);
    }

    public async void BeginStartup()
    {
        var services = _services ?? AppServices.Create();
        _services = services;
        App.Services = services;

        // Laisse la première passe de rendu s'exécuter (largeur réelle de la barre).
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Loaded);

        var progress = new Progress<StartupProgress>(UpdateProgress);

        var initSucceeded = true;
        try
        {
            await services.InitializeAsync(progress);
        }
        catch (Exception ex)
        {
            initSucceeded = false;
            ErrorText.Text = $"Initialisation partielle : {ex.Message}";
            ErrorText.Visibility = Visibility.Visible;
            UpdateProgress(new StartupProgress { Step = "Mode dégradé", Percent = 100 });
        }

        // On attend la fin réelle de l'animation d'entrée (0,95 s), avec un
        // filet de sécurité si le rendu échoue ou si l'animation est coupée.
        await Task.WhenAny(_entrance.Task, Task.Delay(TimeSpan.FromSeconds(2.5)));

        var main = new MainWindow(services)
        {
            ReducedMotion = services.Settings.Current.ReducedAnimations || !services.Settings.Current.AnimationsEnabled
        };

        if (!initSucceeded)
            main.ShowEngineWarning = true;

        Application.Current.MainWindow = main;
        main.Show();
        main.PlayIntro();
        Close();
    }

    private void UpdateProgress(StartupProgress progress)
    {
        StepText.Text = progress.Step;
        PercentText.Text = $"{progress.Percent} %";

        var width = Math.Max(0, (ActualWidth - 96) * progress.Percent / 100.0);
        var animation = new DoubleAnimation(ProgressFill.Width, width, TimeSpan.FromSeconds(0.35))
        {
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.HoldEnd
        };
        ProgressFill.BeginAnimation(WidthProperty, animation);
    }
}