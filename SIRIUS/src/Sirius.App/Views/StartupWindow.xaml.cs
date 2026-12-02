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
        Logo.ReducedMotion = ReducedMotion;
        Logo.EntranceCompleted += (_, _) => _entrance.TrySetResult();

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
            Logo.PlayEntrance();
            return;
        }

        // Le bloc logo traverse la fenêtre de la droite vers la gauche.
        LogoEntrance.X = 470;
        var travel = new DoubleAnimation(470, 0, TimeSpan.FromSeconds(1.7))
        {
            EasingFunction = new QuinticEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.HoldEnd
        };
        LogoEntrance.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, travel);

        Logo.PlayEntrance();

        TitleText.Opacity = 0;
        var titleFade = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.7))
        {
            BeginTime = TimeSpan.FromSeconds(0.55),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.HoldEnd
        };
        TitleText.BeginAnimation(OpacityProperty, titleFade);

        SloganText.Opacity = 0;
        var sloganFade = new DoubleAnimation(0, 1, TimeSpan.FromSeconds(0.8))
        {
            BeginTime = TimeSpan.FromSeconds(0.85),
            EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
            FillBehavior = FillBehavior.HoldEnd
        };
        SloganText.BeginAnimation(OpacityProperty, sloganFade);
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

        // On attend la fin réelle de l'animation d'entrée. Le délai de 4 s n'est
        // qu'un filet de sécurité si le rendu 3D est indisponible sur la machine.
        await Task.WhenAny(_entrance.Task, Task.Delay(TimeSpan.FromSeconds(4)));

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