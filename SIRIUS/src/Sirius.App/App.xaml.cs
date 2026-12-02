using System.Windows;
using Sirius.App.Configuration;
using Sirius.App.Services;
using Sirius.App.Views;
using Sirius.Core.Configuration;

namespace Sirius.App;

public partial class App : Application
{
    public static AppServices Services { get; internal set; } = null!;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        DispatcherUnhandledException += (_, args) =>
        {
            MessageBox.Show(
                $"Une erreur inattendue s'est produite :\n\n{args.Exception.Message}",
                "SIRIUS",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
            args.Handled = true;
        };

        AppPaths.EnsureCreated();

        var startup = new StartupWindow();
        MainWindow = startup;
        startup.Show();

        startup.BeginStartup();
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

        base.OnExit(e);
    }
}