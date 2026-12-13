using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Sirius.App.Configuration;
using Sirius.App.Services;
using Sirius.App.Views;
using Sirius.Core.Common;
using Sirius.Core.Configuration;

namespace Sirius.App;

public partial class App : Application
{
    private bool _crashHandled;
    private string? _lastCommandError;
    private DateTime _lastCommandErrorUtc;

    public static AppServices Services { get; internal set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        AppLog.Write("démarrage", $"SIRUS {AppInfo.Version} — {Environment.OSVersion} — {Environment.Version}");
        AttachCrashHandling();
        AttachBindingLog();

        CommandErrors.Handler = OnCommandError;
        Sirius.Torrenting.TorrentEngine.Log = message => AppLog.Write("moteur", message);

        AppPaths.EnsureCreated();

        // SIRIUS est portable : au premier démarrage, il se pose lui-même sur le
        // Bureau. Un échec n'empêche jamais le lancement.
        DesktopShortcut.Ensure();

        var startup = new StartupWindow();
        MainWindow = startup;
        startup.Show();

        startup.BeginStartup();
    }

    // ------------------------------------------------------------------
    // Diagnostic
    // ------------------------------------------------------------------

    private void AttachCrashHandling()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;

        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
        {
            if (args.ExceptionObject is Exception exception)
                AppLog.Error("exception fatale", exception);
            else
                AppLog.Write("exception fatale", args.ExceptionObject?.ToString() ?? "inconnue");
        };

        TaskScheduler.UnobservedTaskException += (_, args) =>
        {
            AppLog.Error("tâche non observée", args.Exception);
            args.SetObserved();
        };
    }

    /// <summary>
    /// Une seule boîte de dialogue, puis fermeture propre : sans ce garde-fou,
    /// une exception qui se reproduit à chaque passe de rendu ouvrait une
    /// cascade de fenêtres d'erreur (constaté sur une liaison TwoWay invalide).
    /// </summary>
    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs args)
    {
        args.Handled = true;

        // Une erreur de liaison XAML (propriété en lecture seule ciblée par une
        // liaison TwoWay, source absente…) est un défaut d'affichage, pas un
        // plantage : on la consigne et l'application continue.
        if (EstErreurDeLiaison(args.Exception))
        {
            AppLog.Error("liaison XAML", args.Exception);
            return;
        }

        if (_crashHandled)
            return;

        _crashHandled = true;
        AppLog.Error("exception non gérée", args.Exception);

        try
        {
            MessageBox.Show(
                "SIRUS a rencontré une erreur inattendue et doit se fermer.\n\n" +
                $"Détail : {args.Exception.Message}\n\n" +
                $"Un rapport détaillé a été enregistré dans :\n{AppLog.FilePath}",
                "SIRUS",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
        catch
        {
            // Une boîte de dialogue impossible à afficher ne doit pas bloquer l'arrêt.
        }

        Shutdown(-1);
    }

    private static bool EstErreurDeLiaison(Exception? exception)
        => exception is InvalidOperationException &&
           (exception.Message.Contains("liaison", StringComparison.OrdinalIgnoreCase) ||
            exception.Message.Contains("binding", StringComparison.OrdinalIgnoreCase) ||
            exception.Message.Contains("TwoWay", StringComparison.OrdinalIgnoreCase));

    private static void AttachBindingLog()
    {
        try
        {
            PresentationTraceSources.Refresh();
            PresentationTraceSources.DataBindingSource.Switch.Level = SourceLevels.Error;

            var listener = new TextWriterTraceListener(Path.Combine(AppLog.LogDirectory, "binding-errors.log"));
            Trace.AutoFlush = true;
            PresentationTraceSources.DataBindingSource.Listeners.Add(listener);
        }
        catch
        {
            // Le diagnostic des liaisons est best-effort.
        }
    }

    /// <summary>
    /// Toute commande qui échoue est journalisée et signalée par une
    /// notification, jamais par un arrêt de l'application.
    /// </summary>
    private void OnCommandError(Exception exception)
    {
        AppLog.Error("commande", exception);

        // Anti-doublon : une commande peut échouer plusieurs fois d'affilée.
        var message = exception.Message;
        var now = DateTime.UtcNow;
        if (message == _lastCommandError && now - _lastCommandErrorUtc < TimeSpan.FromSeconds(3))
            return;

        _lastCommandError = message;
        _lastCommandErrorUtc = now;

        if (!Dispatcher.CheckAccess())
        {
            Dispatcher.BeginInvoke(new Action(() => NotifyCommandError(exception)));
            return;
        }

        NotifyCommandError(exception);
    }

    private static void NotifyCommandError(Exception exception)
    {
        try
        {
            Services?.Notifications.Error("Opération impossible", exception.Message);
        }
        catch
        {
            // Le service de notifications peut ne pas encore exister (démarrage).
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try
        {
            // Arrêt best-effort du moteur (sauvegarde DHT / fast-resume).
            Services?.DisposeAsync().AsTask().Wait(TimeSpan.FromSeconds(3));
        }
        catch
        {
            // L'arrêt du moteur ne doit jamais bloquer la fermeture.
        }

        // Mise à jour prête : l'exécutable est remplacé juste après la sortie du
        // processus, pour que le prochain lancement soit déjà à jour.
        if (Services?.Update.EstPrete == true || UpdateService.MiseAJourEnAttente())
            UpdateService.AppliquerALaFermeture();

        AppLog.Write("arrêt", "Fermeture de SIRIUS.");
        base.OnExit(e);
    }
}
